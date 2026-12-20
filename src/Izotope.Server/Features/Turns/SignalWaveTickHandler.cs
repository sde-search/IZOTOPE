using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 300: обработка распространяющихся волн (signal_waves) и отражённого эха (pending_echoes)
/// на каждом часовом тике.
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

    public SignalWaveTickHandler(
        SignalWaveRepository? waveRepo = null,
        RadarContactQuery? contactQuery = null,
        AntennaRepository? antennaRepo = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null,
        RadarEchoRepository? echoRepo = null,
        RadarTimingOptions? timing = null,
        WorldRepository? worldRepo = null)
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
    }

    public Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default) =>
        ProcessTickAsync(context.CurrentTurn, context.Realtime, ct);

    public Task ProcessTickAsync(long currentTurn, CancellationToken ct = default) =>
        ProcessTickAsync(currentTurn, null, ct);

    public async Task ProcessTickAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        CancellationToken ct = default)
    {
        if (_waveRepo == null || _contactQuery == null)
            return;

        await PropagateActiveWavesAsync(currentTurn, realtime, ct);
        await DeliverArrivedEchoesAsync(currentTurn, realtime, ct);
        await EmitWavesSyncedAsync(currentTurn, realtime, ct);
    }

    private async Task PropagateActiveWavesAsync(
        long currentTurn,
        IRealtimeBuffer? realtime,
        CancellationToken ct)
    {
        var waves = await _waveRepo!.GetActiveWavesAsync(ct);
        foreach (var wave in waves)
        {
            var prevR = wave.CurrentRadius;
            var nextR = Math.Min(wave.MaxRadius, prevR + wave.Speed);

            var candidates = await _contactQuery!.FindInBoxAsync(
                wave.OriginX, wave.OriginY, nextR, wave.SenderShipId, 2_000, ct);

            foreach (var c in candidates)
            {
                if (!WaveGeometry.IsInWaveRing(wave.OriginX, wave.OriginY, c.X, c.Y, prevR, nextR))
                    continue;
                if (!WaveGeometry.IsInSector(wave.OriginX, wave.OriginY, c.X, c.Y, wave.AngleStart, wave.AngleEnd))
                    continue;

                if (wave.Kind == "scan_pulse")
                    await HandleScanHitAsync(wave, c, currentTurn, realtime, ct);
                else if (wave.Kind == "chat_message" && EntityTemplates.HasCapability(c.TemplateName, EntityCapabilities.CanReceiveChat))
                    await HandleChatHitAsync(wave, c, currentTurn, realtime, ct);
            }

            await _waveRepo.AdvanceOrDeleteWaveAsync(wave.Id, nextR, wave.MaxRadius, ct);
        }
    }

    private async Task HandleScanHitAsync(
        SignalWaveRecord wave,
        RadarCandidate target,
        long currentTurn,
        IRealtimeBuffer? realtime,
        CancellationToken ct)
    {
        var dist = (long)IntegerMath.Sqrt(WaveGeometry.DistSq(wave.OriginX, wave.OriginY, target.X, target.Y));
        var arrivalTurn = ScannerPhysics.ComputeEchoArrivalTurn(currentTurn, dist, wave.Speed);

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
        }, ct);

        // Если импульс задел чужой корабль с включённым приёмом — цель узнаёт раньше возврата эха!
        if (EntityTemplates.HasCapability(target.TemplateName, EntityCapabilities.HasAntenna)
            && await IsShipReceivingAsync(target.Id, currentTurn, ct))
        {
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
                        EntityId = target.Id.ToString(CultureInfo.InvariantCulture),
                        BearingDeg = bearing,
                        Kind = "scan_alert",
                        OriginGlyph = _codec?.EncodeStable(wave.OriginX, wave.OriginY),
                        DetectedAtUtc = DateTimeOffset.UtcNow,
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
    }

    private async Task HandleChatHitAsync(
        SignalWaveRecord wave,
        RadarCandidate targetShip,
        long currentTurn,
        IRealtimeBuffer? realtime,
        CancellationToken ct)
    {
        if (!await IsShipReceivingAsync(targetShip.Id, currentTurn, ct))
            return;

        var fromBearing = WaveGeometry.ApproximateBearingDeg(targetShip.X, targetShip.Y, wave.OriginX, wave.OriginY);
        if (realtime != null)
        {
            var (bearing, _) = PolarProjection.Compute(
                targetShip.X, targetShip.Y, wave.OriginX, wave.OriginY);
            var payload = new CommsMessagePayload
            {
                EntityId = targetShip.Id.ToString(CultureInfo.InvariantCulture),
                BearingDeg = bearing,
                SenderGlyph = _codec?.EncodeStable(wave.OriginX, wave.OriginY),
                Message = wave.Payload,
                ReceivedAtUtc = DateTimeOffset.UtcNow,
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
        CancellationToken ct)
    {
        var arrived = await _waveRepo!.PopArrivedEchoesAsync(currentTurn, ct);
        foreach (var echo in arrived)
        {
            var isNew = _exploredRepo != null
                && await _exploredRepo.MarkExploredAsync(echo.TargetX, echo.TargetY, echo.SenderPlayerId, currentTurn, ct);

            var glyph = _codec?.EncodeStable(echo.TargetX, echo.TargetY);
            if (glyph != null)
            {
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
                    SignatureClass = "unknown_mass",
                    SignalStrengthPermille = 1000,
                    DetectedAtUtc = detected,
                    ExpiresAtUtc = detected + ttl,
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
                    };
                    var dto = PolarRadarMapper.ToEchoDto(
                        stored, observer?.X ?? 0, observer?.Y ?? 0);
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
        CancellationToken ct)
    {
        if (realtime == null || _waveRepo == null || _codec == null)
            return;
        var active = await _waveRepo.GetActiveWavesAsync(ct);
        if (active.Count == 0)
            return;
        var anchor = DateTimeOffset.UtcNow;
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
                    EntityId = group.Key.ToString(CultureInfo.InvariantCulture),
                    ServerUtc = anchor,
                    AnchorUtc = anchor,
                    Waves = waves,
                });
        }
    }

    private async Task<bool> IsShipReceivingAsync(long shipId, long currentTurn, CancellationToken ct)
    {
        if (_antennaRepo == null) return false;
        var (mode, until) = await _antennaRepo.GetAsync(shipId, ct);
        if (currentTurn < until) return false;
        return mode is "receive" or "radar-passive" or "radar-active";
    }
}
