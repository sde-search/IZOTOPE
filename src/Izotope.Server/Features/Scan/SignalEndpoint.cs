using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Scan;

/// <summary>
/// Физические волны: POST /api/scan/pulse, POST /api/scan/chat, GET /api/scan/waves.
/// Списывает реальный Protium (101) → Slag (216) в TigerBeetle за запуск импульса/чата.
/// </summary>
public static class SignalEndpoint
{
    private const long BaseShipSpeed = 42;
    private static ulong _pulseSeq = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static IEndpointRouteBuilder MapSignalEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/scan/pulse", async (
            HttpContext http,
            PulseRequest req,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            TurnStateRepository turns,
            SignalWaveRepository waves,
            PlayerEventRepository eventsRepo,
            RadarOptions options) =>
        {
            return await LaunchWaveAsync(
                http, req, "scan_pulse",
                navRepo, antennaRepo, turns, waves, eventsRepo, options);
        });

        app.MapPost("/api/scan/chat", async (
            HttpContext http,
            PulseRequest req,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            TurnStateRepository turns,
            SignalWaveRepository waves,
            PlayerEventRepository eventsRepo,
            RadarOptions options) =>
        {
            if (string.IsNullOrWhiteSpace(req.Message))
                return Results.BadRequest(new { error = "Текст сообщения пуст" });
            if (req.Message.Length > 280)
                return Results.BadRequest(new { error = "Сообщение слишком длинное (макс. 280 символов)" });

            return await LaunchWaveAsync(
                http, req, "chat_message",
                navRepo, antennaRepo, turns, waves, eventsRepo, options);
        });

        app.MapGet("/api/scan/waves", async (SignalWaveRepository waves, CancellationToken ct) =>
        {
            var active = await waves.GetActiveWavesAsync(ct);
            return Results.Ok(active.Select(w => new
            {
                id = w.Id,
                kind = w.Kind,
                originX = w.OriginX,
                originY = w.OriginY,
                angleStart = w.AngleStart,
                angleEnd = w.AngleEnd,
                speed = w.Speed,
                currentRadius = w.CurrentRadius,
                maxRadius = w.MaxRadius,
            }));
        });

        return app;
    }

    private static async Task<IResult> LaunchWaveAsync(
        HttpContext http,
        PulseRequest req,
        string kind,
        NavigationRepository navRepo,
        AntennaRepository antennaRepo,
        TurnStateRepository turns,
        SignalWaveRepository waves,
        PlayerEventRepository eventsRepo,
        RadarOptions options)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();

        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        var status = await navRepo.GetStatusAsync(player.ShipEntityId);
        if (status == null)
            return Results.NotFound(new { error = "Корабль не найден" });

        var (x, y, _, _, _) = status.Value;
        var (mode, until) = await antennaRepo.GetAsync(player.ShipEntityId);
        var turn = await turns.GetCurrentTurnAsync();
        if (turn < until)
            return Results.Conflict(new { error = $"Антенна на перестройке до хода #{until}" });

        if (mode != "transmit" && mode != "radar-active")
            return Results.Conflict(new { error = "Для передачи нужен режим антенны «Передача» или «Импульс»" });

        var width = WaveGeometry.SectorWidth(req.AngleStart, req.AngleEnd);
        var spec = ScannerSpec.Basic; // [STUB] состав сканера будет читаться из TigerBeetle/slots корабля
        var speed = ScannerPhysics.ComputeSignalSpeed(BaseShipSpeed, spec);
        var maxRange = ScannerPhysics.ComputeBeamRange(spec, width, options.PassiveRadius);
        var energyCost = ScannerPhysics.ComputePulseEnergyCost(spec, new UInt128(0, FuelPhysics.BasePulseFuelCost));

        var ledger = http.RequestServices.GetService<TigerBeetleLedgerService>();
        if (ledger != null && energyCost > UInt128.Zero)
        {
            var shipEid = new EntityId((ulong)player.ShipEntityId);
            var balance = await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium));
            if (balance.Value < energyCost)
                return Results.Conflict(new { error = $"Недостаточно топлива (нужно {energyCost}, в баке {balance.Value})" });

            await ledger.CreateAccountAsync(shipEid, SubstanceLedgers.Slag);
            var seq1 = Interlocked.Increment(ref _pulseSeq);
            var seq2 = Interlocked.Increment(ref _pulseSeq);
            await ledger.TransferBatchLinkedAsync([
                (AccountId.From(shipEid, SubstanceLedgers.Protium),
                 AccountId.From(SystemEntityIds.SynthesisVault, SubstanceLedgers.Protium),
                 new QuantumMass(energyCost), new UInt128(0x50554C53_0001UL, seq1)),
                (AccountId.From(SystemEntityIds.SynthesisMint, SubstanceLedgers.Slag),
                 AccountId.From(shipEid, SubstanceLedgers.Slag),
                 new QuantumMass(energyCost), new UInt128(0x50554C53_0001UL, seq2)),
            ], linked: false);
        }

        var waveId = await waves.CreateWaveAsync(new SignalWaveRecord
        {
            SenderShipId = player.ShipEntityId,
            SenderPlayerId = player.PlayerId,
            Kind = kind,
            OriginX = x,
            OriginY = y,
            AngleStart = req.AngleStart,
            AngleEnd = req.AngleEnd,
            Speed = speed,
            MaxRadius = maxRange,
            Payload = kind == "chat_message" ? req.Message.Trim() : string.Empty,
            CreatedTurn = turn,
        });

        var sectorLabel = width >= 360 ? "360° (круг)" : $"{req.AngleStart}°–{req.AngleEnd}° (ширина {width}°)";
        var logText = kind == "chat_message"
            ? $"Отправлено сообщение в сектор {sectorLabel} (дальность {maxRange}, скорость {speed} ед/ч): «{req.Message.Trim()}»"
            : $"Запущен импульс сканера в сектор {sectorLabel} (дальность {maxRange}, скорость {speed} ед/ч, эхо вернётся по мере отражения)";
        await eventsRepo.AppendAsync(player.PlayerId, turn, kind, logText);

        return Results.Ok(new
        {
            waveId,
            kind,
            angleStart = req.AngleStart,
            angleEnd = req.AngleEnd,
            sectorWidth = width,
            speed,
            maxRadius = maxRange,
            energyCostStub = energyCost.ToString(),
        });
    }
}
