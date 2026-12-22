using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 300: обработка распространяющихся волн (signal_waves) и отражённого эха (pending_echoes)
/// на каждом real-time тике (dtSeconds) с использованием SpatialGrid.
/// </summary>
public sealed class SignalWaveTickHandler : IServerTurnPhase
{
    public int Order => 300;
    private readonly SignalWaveRepository? _waveRepo;
    private readonly RadarContactQuery? _contactQuery;
    private readonly AntennaRepository? _antennaRepo;
    private readonly ExploredSectorRepository? _exploredRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly GlyphCodec? _codec;
    private readonly RadarEchoRepository? _echoRepo;
    private readonly RadarTimingOptions? _timing;
    private readonly WorldRepository? _worldRepo;
    private readonly SpatialGrid? _grid;
    private readonly PlayerDiscoveryRepository? _discoveryRepo;
    private IReadOnlyList<RadarCandidate>? _starsCache;

    public SignalWaveTickHandler(
        SignalWaveRepository? waveRepo = null,
        RadarContactQuery? contactQuery = null,
        AntennaRepository? antennaRepo = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null,
        RadarEchoRepository? echoRepo = null,
        RadarTimingOptions? timing = null,
        WorldRepository? worldRepo = null,
        SpatialGrid? grid = null,
        PlayerDiscoveryRepository? discoveryRepo = null)
    {
        _waveRepo = waveRepo;
        _contactQuery = contactQuery;
        _antennaRepo = antennaRepo;
        _exploredRepo = exploredRepo;
        _eventsRepo = eventsRepo;
        _codec = codec;
        _echoRepo = echoRepo;
        _timing = timing;
        _worldRepo = worldRepo;
        _grid = grid;
        _discoveryRepo = discoveryRepo;
    }

    public Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default) =>
        ProcessTickAsync(context.CurrentTurn, context.Realtime, context.DtSeconds, context.ServerUtc, ct);

    public Task ProcessTickAsync(long currentTurn, CancellationToken ct = default) =>
        ProcessTickAsync(currentTurn, null, 3600, DateTimeOffset.UtcNow, ct);

    public Task ProcessTickAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        CancellationToken ct = default) =>
        ProcessTickAsync(currentTurn, realtime, 3600, DateTimeOffset.UtcNow, ct);

    public async Task ProcessTickAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        long dtSeconds,
        DateTimeOffset serverUtc,
        CancellationToken ct = default)
    {
        if (_waveRepo == null || _contactQuery == null)
            return;
        if (!await _waveRepo.HasPendingWorkAsync(currentTurn, serverUtc, ct))
            return;

        var active = await PropagateActiveWavesAsync(currentTurn, realtime, dtSeconds, serverUtc, ct);
        await DeliverArrivedEchoesAsync(currentTurn, realtime, serverUtc, ct);
        await EmitWavesSyncedAsync(currentTurn, realtime, serverUtc, active, ct);
    }

    private async Task<IReadOnlyList<SignalWaveRecord>> PropagateActiveWavesAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        long dtSeconds,
        DateTimeOffset serverUtc,
        CancellationToken ct)
    {
        var waves = await _waveRepo!.GetActiveWavesAsync(ct);
        var updated = new List<SignalWaveRecord>(waves.Count);
        var steps = new List<SignalWaveRepository.WaveStep>(waves.Count);
        foreach (var wave in waves)
        {
            var prevR = wave.CurrentRadius;
            var (nextR, nextRem) = WaveGeometry.AdvanceRadius(
                prevR, wave.MaxRadius, wave.Speed, dtSeconds, wave.RadiusRemainder);
            var done = nextR >= wave.MaxRadius;
            if (!done)
                updated.Add(new SignalWaveRecord
                {
                    Id = wave.Id,
                    SenderShipId = wave.SenderShipId,
                    SenderPlayerId = wave.SenderPlayerId,
                    Kind = wave.Kind,
                    OriginX = wave.OriginX,
                    OriginY = wave.OriginY,
                    AngleStart = wave.AngleStart,
                    AngleEnd = wave.AngleEnd,
                    Speed = wave.Speed,
                    MaxRadius = wave.MaxRadius,
                    CurrentRadius = nextR,
                    Payload = wave.Payload,
                    CreatedTurn = wave.CreatedTurn,
                    EmittedAtUtc = wave.EmittedAtUtc,
                    RadiusRemainder = nextRem,
                });
            steps.Add(new SignalWaveRepository.WaveStep(wave.Id, nextR, wave.MaxRadius, nextRem));

            if (nextR <= prevR && dtSeconds < 3600 && wave.Speed > 0)
                continue;

            if (wave.Kind == "interstellar_scan")
            {
                var stars = await GetStarsAsync(ct);
                foreach (var star in stars)
                {
                    if (star.Id == wave.SenderShipId)
                        continue;
                    if (!WaveGeometry.IsInWaveRing(wave.OriginX, wave.OriginY, star.X, star.Y, prevR, nextR))
                        continue;
                    if (!WaveGeometry.IsInSector(wave.OriginX, wave.OriginY, star.X, star.Y, wave.AngleStart, wave.AngleEnd))
                        continue;
                    await HandleScanHitAsync(
                        wave, star, currentTurn, realtime, serverUtc, ct, compositionRevealed: false);
                }

                var ships = _worldRepo != null ? await _worldRepo.GetAntennaShipsAsync(ct) : [];
                foreach (var ship in ships)
                {
                    if (ship.Id == wave.SenderShipId)
                        continue;
                    if (!WaveGeometry.IsInWaveRing(wave.OriginX, wave.OriginY, ship.X, ship.Y, prevR, nextR))
                        continue;
                    if (!WaveGeometry.IsInSector(wave.OriginX, wave.OriginY, ship.X, ship.Y, wave.AngleStart, wave.AngleEnd))
                        continue;
                    await SendScanAlertAsync(wave, ship, currentTurn, realtime, serverUtc, ct);
                }

                continue;
            }

            IReadOnlyList<RadarCandidate> candidates;
            if (_grid != null && _grid.Count > 0)
            {
                var cells = _grid.QueryBox(
                    wave.OriginX - nextR, wave.OriginX + nextR,
                    wave.OriginY - nextR, wave.OriginY + nextR);
                var list = new List<RadarCandidate>();
                foreach (var c in cells)
                {
                    if (c.Id == wave.SenderShipId)
                        continue;
                    list.Add(new RadarCandidate(c.Id, c.TemplateName, c.X, c.Y));
                    if (list.Count >= 2_000)
                        break;
                }
                candidates = list;
            }
            else
            {
                candidates = await _contactQuery!.FindInBoxAsync(
                    wave.OriginX, wave.OriginY, nextR, wave.SenderShipId, 2_000, ct);
            }

            foreach (var c in candidates)
            {
                if (!WaveGeometry.IsInWaveRing(wave.OriginX, wave.OriginY, c.X, c.Y, prevR, nextR))
                    continue;
                if (!WaveGeometry.IsInSector(wave.OriginX, wave.OriginY, c.X, c.Y, wave.AngleStart, wave.AngleEnd))
                    continue;

                if (wave.Kind == "scan_pulse")
                    await HandleScanHitAsync(wave, c, currentTurn, realtime, serverUtc, ct);
                else if (wave.Kind == "chat_message" && EntityTemplates.HasCapability(c.TemplateName, EntityCapabilities.CanReceiveChat))
                    await HandleChatHitAsync(wave, c, currentTurn, realtime, serverUtc, ct);
            }
        }

        await _waveRepo.ApplyWaveStepsAsync(steps, ct);
        return updated;
    }

    private async Task HandleScanHitAsync(
        SignalWaveRecord wave,
        RadarCandidate target,
        long currentTurn,
        IRealtimeBuffer? realtime,
        DateTimeOffset nowUtc,
        CancellationToken ct,
        bool compositionRevealed = true)
    {
        var dist = (long)IntegerMath.Sqrt(WaveGeometry.DistSq(wave.OriginX, wave.OriginY, target.X, target.Y));
        var arrivalTurn = ScannerPhysics.ComputeEchoArrivalTurn(currentTurn, dist, wave.Speed);
        var arrivalSeconds = wave.Speed > 0
            ? (long)((dist * IntegerRateAccumulator.SecondsPerHour + wave.Speed - 1) / wave.Speed)
            : 0;

        await _waveRepo!.AddPendingEchoAsync(new PendingEchoRecord
        {
            SenderPlayerId = wave.SenderPlayerId,
            SenderShipId = wave.SenderShipId,
            TargetEntityId = target.Id,
            TargetX = target.X,
            TargetY = target.Y,
            TargetTemplate = target.TemplateName,
            HitTurn = currentTurn,
            ArrivalTurn = arrivalTurn,
            WaveId = wave.Id,
            ArrivalUtc = nowUtc.AddSeconds(arrivalSeconds),
            CompositionRevealed = compositionRevealed,
        }, ct);

        await SendScanAlertAsync(wave, target, currentTurn, realtime, nowUtc, ct);
    }

    private async Task SendScanAlertAsync(
        SignalWaveRecord wave,
        RadarCandidate target,
        long currentTurn,
        IRealtimeBuffer? realtime,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (!EntityTemplates.HasCapability(target.TemplateName, EntityCapabilities.HasAntenna)
            || !await IsShipReceivingAsync(target.Id, currentTurn, nowUtc, ct))
            return;

        var fromBearing = WaveGeometry.ApproximateBearingDeg(target.X, target.Y, wave.OriginX, wave.OriginY);
        if (realtime != null)
        {
            var (bearing, _) = PolarProjection.Compute(
                target.X, target.Y, wave.OriginX, wave.OriginY);
            realtime.Enqueue(
                RealtimeStreams.Entity(target.Id),
                currentTurn,
                RealtimeEventTypes.RadarAlertReceived,
                new PolarAlertPayload
                {
                    EntityId = target.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    BearingDeg = bearing,
                    Kind = "scan_alert",
                    OriginGlyph = _codec?.EncodeStable(wave.OriginX, wave.OriginY),
                    DetectedAtUtc = nowUtc,
                });
        }

        if (_eventsRepo != null)
        {
            await _eventsRepo.AppendByShipAsync(
                target.Id,
                currentTurn,
                "scan_alert",
                $"Зафиксирован чужой сканирующий импульс с направления {fromBearing}°!",
                ct);
        }
    }

    private async Task HandleChatHitAsync(
        SignalWaveRecord wave,
        RadarCandidate targetShip,
        long currentTurn,
        IRealtimeBuffer? realtime,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (!await IsShipReceivingAsync(targetShip.Id, currentTurn, nowUtc, ct))
            return;

        var fromBearing = WaveGeometry.ApproximateBearingDeg(targetShip.X, targetShip.Y, wave.OriginX, wave.OriginY);
        if (realtime != null)
        {
            var (bearing, _) = PolarProjection.Compute(
                targetShip.X, targetShip.Y, wave.OriginX, wave.OriginY);
            var payload = new CommsMessagePayload
            {
                EntityId = targetShip.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                BearingDeg = bearing,
                SenderGlyph = _codec?.EncodeStable(wave.OriginX, wave.OriginY),
                Message = wave.Payload,
                ReceivedAtUtc = nowUtc,
                Turn = currentTurn,
            };
            realtime.Enqueue(
                RealtimeStreams.Entity(targetShip.Id),
                currentTurn,
                RealtimeEventTypes.CommsMessageReceived,
                payload);
            var targetEntity = _worldRepo != null
                ? await _worldRepo.GetEntityWithSlotsAsync(targetShip.Id, ct)
                : null;
            if (targetEntity?.ControllerPlayerId is long targetPlayerId)
            {
                realtime.Enqueue(
                    RealtimeStreams.Player(targetPlayerId),
                    currentTurn,
                    RealtimeEventTypes.CommsMessageReceived,
                    payload);
            }
        }

        if (_eventsRepo != null)
        {
            await _eventsRepo.AppendByShipAsync(
                targetShip.Id,
                currentTurn,
                "chat_in",
                $"Входящее сообщение (азимут {fromBearing}°): «{wave.Payload}»",
                ct);
        }
    }

    private async Task DeliverArrivedEchoesAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var arrived = await _waveRepo!.PopArrivedEchoesAsync(currentTurn, nowUtc, ct);
        var discoveredEntities = new Dictionary<long, WorldEntityRecord>();
        if (_worldRepo != null && _discoveryRepo != null)
        {
            var staticIds = arrived
                .Where(e => !EntityTemplates.HasCapability(e.TargetTemplate, EntityCapabilities.CanMove))
                .Select(e => e.TargetEntityId)
                .Where(id => id > 0)
                .Distinct()
                .ToList();
            if (staticIds.Count > 0)
            {
                foreach (var entity in await _worldRepo.GetEntitiesWithSlotsByIdsAsync(staticIds, ct))
                    discoveredEntities[entity.Id] = entity;
            }
        }

        foreach (var echo in arrived)
        {
            var isNew = _exploredRepo != null
                && await _exploredRepo.MarkExploredAsync(echo.TargetX, echo.TargetY, echo.SenderPlayerId, currentTurn, ct);

            var glyph = _codec?.EncodeStable(echo.TargetX, echo.TargetY);
            if (glyph != null)
            {
                var charted = false;
                var discoveryStatus = "transient";
                if (_discoveryRepo != null
                    && !EntityTemplates.HasCapability(echo.TargetTemplate, EntityCapabilities.CanMove))
                {
                    discoveredEntities.TryGetValue(echo.TargetEntityId, out var entity);
                    var reveal = echo.CompositionRevealed;
                    var snapshotJson = reveal && entity != null
                        ? RadarCompositionSnapshotBuilder.BuildSnapshotJson(entity)
                        : null;
                    var displayName = string.IsNullOrWhiteSpace(entity?.DisplayName)
                        ? null
                        : entity!.DisplayName;
                    var alreadyKnown = await _discoveryRepo.GetAsync(
                        echo.SenderPlayerId, echo.TargetEntityId, ct) != null;
                    charted = await _discoveryRepo.RecordIfStaticAsync(
                        echo.SenderPlayerId, echo.TargetEntityId, echo.TargetTemplate,
                        echo.TargetX, echo.TargetY, glyph,
                        displayName, snapshotJson, nowUtc, ct: ct,
                        compositionRevealed: reveal);
                    if (charted)
                        discoveryStatus = alreadyKnown ? "repeat" : "new";
                }

                var detected = DateTimeOffset.UtcNow;
                var ttl = (_timing ?? new RadarTimingOptions()).EchoTtl();
                var record = new RadarEchoRecord
                {
                    ObserverEntityId = echo.SenderShipId,
                    ObserverPlayerId = echo.SenderPlayerId,
                    WaveId = echo.WaveId,
                    TargetEntityId = echo.TargetEntityId,
                    TargetGlyph = glyph,
                    TargetX = echo.TargetX,
                    TargetY = echo.TargetY,
                    SignatureClass = charted ? echo.TargetTemplate : "unknown_mass",
                    SignalStrengthPermille = 1000,
                    DetectedAtUtc = detected,
                    ExpiresAtUtc = detected + ttl,
                    Charted = charted,
                    DiscoveryStatus = discoveryStatus,
                };
                var echoId = _echoRepo != null ? await _echoRepo.AddAsync(record, ct) : 0;

                if (realtime != null)
                {
                    var observer = _worldRepo != null
                        ? await _worldRepo.GetEntityWithSlotsAsync(echo.SenderShipId, ct)
                        : null;
                    var stored = new RadarEchoRecord
                    {
                        Id = echoId,
                        ObserverEntityId = record.ObserverEntityId,
                        ObserverPlayerId = record.ObserverPlayerId,
                        WaveId = record.WaveId,
                        TargetEntityId = record.TargetEntityId,
                        TargetGlyph = record.TargetGlyph,
                        TargetX = record.TargetX,
                        TargetY = record.TargetY,
                        SignatureClass = record.SignatureClass,
                        SignalStrengthPermille = record.SignalStrengthPermille,
                        DetectedAtUtc = record.DetectedAtUtc,
                        ExpiresAtUtc = record.ExpiresAtUtc,
                        Charted = record.Charted,
                        DiscoveryStatus = record.DiscoveryStatus,
                    };
                    var dto = PolarRadarMapper.ToEchoDto(
                        stored, observer?.X ?? 0, observer?.Y ?? 0,
                        echo.TargetEntityId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        charted, discoveryStatus);
                    realtime.Enqueue(
                        RealtimeStreams.Entity(echo.SenderShipId),
                        currentTurn,
                        RealtimeEventTypes.EchoReceived,
                        dto);
                }

                if (_eventsRepo != null)
                {
                    var note = isNew ? "новое открытие" : "исследован";
                    await _eventsRepo.AppendAsync(
                        echo.SenderPlayerId,
                        currentTurn,
                        "echo",
                        $"Получено эхо сканера: контакт {glyph} ({note})",
                        ct);
                }
            }
        }

        if (_echoRepo != null)
            await _echoRepo.DeleteExpiredAsync(ct);
    }

    private async Task EmitWavesSyncedAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        DateTimeOffset anchor,
        IReadOnlyList<SignalWaveRecord> active,
        CancellationToken ct)
    {
        if (realtime == null || _waveRepo == null || _codec == null)
            return;
        if (active.Count == 0)
            return;
        var interval = (_timing ?? new RadarTimingOptions()).TickIntervalSeconds;
        foreach (var group in active.GroupBy(wave => wave.SenderShipId))
        {
            var sender = _worldRepo != null
                ? await _worldRepo.GetEntityWithSlotsAsync(group.Key, ct)
                : null;
            var sx = sender?.X ?? 0;
            var sy = sender?.Y ?? 0;
            var waves = group
                .Select(wave => PolarRadarMapper.ToWaveDto(
                    wave, group.Key, sx, sy, _codec, interval, anchor))
                .ToList();
            realtime.Enqueue(
                RealtimeStreams.Entity(group.Key),
                currentTurn,
                RealtimeEventTypes.RadarWavesSynced,
                new PolarWavesSyncedPayload
                {
                    EntityId = group.Key.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ServerUtc = anchor,
                    AnchorUtc = anchor,
                    Waves = waves,
                });
        }
    }

    private async Task<IReadOnlyList<RadarCandidate>> GetStarsAsync(CancellationToken ct)
    {
        if (_starsCache != null)
            return _starsCache;
        if (_worldRepo == null)
            return [];
        _starsCache = await _worldRepo.GetStarsAsync(ct);
        return _starsCache;
    }

    private async Task<bool> IsShipReceivingAsync(
        long shipId,
        long currentTurn,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (_antennaRepo == null) return false;
        var (mode, untilTurn, untilUtc) = await _antennaRepo.GetWithUtcAsync(shipId, ct);
        if (!AntennaTiming.IsOnline(untilTurn, untilUtc, currentTurn, nowUtc))
            return false;
        return mode is "receive" or "radar-passive" or "radar-active";
    }
}
