using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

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

    public SignalWaveTickHandler(
        SignalWaveRepository? waveRepo = null,
        RadarContactQuery? contactQuery = null,
        AntennaRepository? antennaRepo = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null)
    {
        _waveRepo = waveRepo;
        _contactQuery = contactQuery;
        _antennaRepo = antennaRepo;
        _exploredRepo = exploredRepo;
        _eventsRepo = eventsRepo;
        _codec = codec;
    }

    public Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default) =>
        ProcessTickAsync(context.CurrentTurn, ct);

    public async Task ProcessTickAsync(long currentTurn, CancellationToken ct = default)
    {
        if (_waveRepo == null || _contactQuery == null)
            return;

        // [STUB] Будущая точка начисления +3% расхода топлива за режим receive
        // и пассивного сбора вещества от ближайшей звезды (Documents/fuel_system.md).

        await PropagateActiveWavesAsync(currentTurn, ct);
        await DeliverArrivedEchoesAsync(currentTurn, ct);
    }

    private async Task PropagateActiveWavesAsync(long currentTurn, CancellationToken ct)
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
                    await HandleScanHitAsync(wave, c, currentTurn, ct);
                else if (wave.Kind == "chat_message" && EntityTemplates.HasCapability(c.TemplateName, EntityCapabilities.CanReceiveChat))
                    await HandleChatHitAsync(wave, c, currentTurn, ct);
            }

            await _waveRepo.AdvanceOrDeleteWaveAsync(wave.Id, nextR, wave.MaxRadius, ct);
        }
    }

    private async Task HandleScanHitAsync(SignalWaveRecord wave, RadarCandidate target, long currentTurn, CancellationToken ct)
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
        }, ct);

        // Если импульс задел чужой корабль с включённым приёмом — цель узнаёт раньше возврата эха!
        if (EntityTemplates.HasCapability(target.TemplateName, EntityCapabilities.HasAntenna)
            && await IsShipReceivingAsync(target.Id, currentTurn, ct))
        {
            var fromBearing = WaveGeometry.ApproximateBearingDeg(target.X, target.Y, wave.OriginX, wave.OriginY);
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

    private async Task HandleChatHitAsync(SignalWaveRecord wave, RadarCandidate targetShip, long currentTurn, CancellationToken ct)
    {
        if (!await IsShipReceivingAsync(targetShip.Id, currentTurn, ct))
            return;

        var fromBearing = WaveGeometry.ApproximateBearingDeg(targetShip.X, targetShip.Y, wave.OriginX, wave.OriginY);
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

    private async Task DeliverArrivedEchoesAsync(long currentTurn, CancellationToken ct)
    {
        var arrived = await _waveRepo!.PopArrivedEchoesAsync(currentTurn, ct);
        foreach (var echo in arrived)
        {
            var isNew = _exploredRepo != null
                && await _exploredRepo.MarkExploredAsync(echo.TargetX, echo.TargetY, echo.SenderPlayerId, currentTurn, ct);

            if (_eventsRepo != null && _codec != null)
            {
                var glyph = _codec.EncodeStable(echo.TargetX, echo.TargetY);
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

    private async Task<bool> IsShipReceivingAsync(long shipId, long currentTurn, CancellationToken ct)
    {
        if (_antennaRepo == null) return false;
        var (mode, until) = await _antennaRepo.GetAsync(shipId, ct);
        if (currentTurn < until) return false;
        return mode is "receive" or "radar-passive" or "radar-active";
    }
}
