using Izotope.Core.Storage;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Scan;

/// <summary>
/// Физические волны: POST /api/scan/pulse, POST /api/scan/chat, GET /api/scan/waves.
/// Списывает реальный Protium (101) → Slag (216) в TigerBeetle за запуск импульса/чата.
/// Характеристики сканера (ScannerSpec) и скорость корабля берутся из дерева слотов.
/// </summary>
public static class SignalEndpoint
{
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
            RadarOptions options,
            RadarTimingOptions timing,
            ShipStatsProvider shipStats,
            ShipFuelProfile fuelProfile,
            WorldRepository? world,
            PropertyFileStore properties,
            GlyphCodec codec,
            EntityCommandGate gate,
            IRealtimeBuffer realtime,
            CancellationToken ct) =>
        {
            return await LaunchWaveAsync(
                http, req, "scan_pulse",
                navRepo, antennaRepo, turns, waves, eventsRepo, options, timing,
                shipStats, fuelProfile, world, properties, codec, gate, realtime, ct);
        });

        app.MapPost("/api/scan/chat", async (
            HttpContext http,
            PulseRequest req,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            TurnStateRepository turns,
            SignalWaveRepository waves,
            PlayerEventRepository eventsRepo,
            RadarOptions options,
            RadarTimingOptions timing,
            ShipStatsProvider shipStats,
            ShipFuelProfile fuelProfile,
            WorldRepository? world,
            PropertyFileStore properties,
            GlyphCodec codec,
            EntityCommandGate gate,
            IRealtimeBuffer realtime,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Message))
                return Results.BadRequest(new { error = "Текст сообщения пуст" });
            if (req.Message.Length > 280)
                return Results.BadRequest(new { error = "Сообщение слишком длинное (макс. 280 символов)" });

            return await LaunchWaveAsync(
                http, req, "chat_message",
                navRepo, antennaRepo, turns, waves, eventsRepo, options, timing,
                shipStats, fuelProfile, world, properties, codec, gate, realtime, ct);
        });

        app.MapGet("/api/scan/waves", async (
            HttpContext http,
            SignalWaveRepository waves,
            GlyphCodec codec,
            CancellationToken ct) =>
        {
            var active = await waves.GetActiveWavesAsync(ct);
            var isAdmin = AdminKeyGuard.IsAuthorized(http.Request);
            return Results.Ok(WaveDescription.Describe(active, codec, isAdmin));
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
        RadarOptions options,
        RadarTimingOptions timing,
        ShipStatsProvider shipStats,
        ShipFuelProfile fuelProfile,
        WorldRepository? world,
        PropertyFileStore properties,
        GlyphCodec codec,
        EntityCommandGate gate,
        IRealtimeBuffer realtime,
        CancellationToken ct)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();

        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        using var lease = await gate.AcquireAsync(player.ShipEntityId, ct);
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
        var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
        var spec = stats.ScannerSpec;
        var baseShipSpeed = stats.MaxSpeed;
        var speed = ScannerPhysics.ComputeSignalSpeed(baseShipSpeed, spec);
        var maxRange = ScannerPhysics.ComputeBeamRange(spec, width, options.PassiveRadius);
        var profile = await fuelProfile.GetAsync(player.ShipEntityId, ct);
        var settings = profile.Settings;
        var energyCost = ScannerPhysics.ComputePulseEnergyCost(spec, FuelMath.PulseCost(settings));
        var burnLedger = new LedgerId(settings.BurnSubstance);
        var wasteLedger = new LedgerId(settings.WasteSubstance);

        var ledger = http.RequestServices.GetService<ILedgerService>();
        if (ledger != null && energyCost > UInt128.Zero)
        {
            var shipEid = new EntityId((ulong)player.ShipEntityId);
            var balance = await ledger.GetBalanceAsync(AccountId.From(shipEid, burnLedger));
            if (balance.Value < energyCost)
                return Results.Conflict(new { error = $"Недостаточно топлива (нужно {energyCost}, в баке {balance.Value})" });

            await ledger.ConvertSubstanceAsync(
                debitEntity: shipEid,
                debitLedger: burnLedger,
                creditEntity: shipEid,
                creditLedger: wasteLedger,
                amount: new QuantumMass(energyCost),
                idempotencyKey: $"signal:{kind}:{player.PlayerId}:{idem.Trim()}");
        }

        var emittedAt = DateTimeOffset.UtcNow;
        var wave = new SignalWaveRecord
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
            EmittedAtUtc = emittedAt,
        };
        var waveId = await waves.CreateWaveAsync(wave);

        var sectorLabel = width >= 360 ? "360° (круг)" : $"{req.AngleStart}°–{req.AngleEnd}° (ширина {width}°)";
        var logText = kind == "chat_message"
            ? $"Отправлено сообщение в сектор {sectorLabel} (дальность {maxRange}, скорость {speed} ед/ч): «{req.Message.Trim()}»"
            : $"Запущен импульс сканера в сектор {sectorLabel} (дальность {maxRange}, скорость {speed} ед/ч, эхо вернётся по мере отражения)";
        await eventsRepo.AppendAsync(player.PlayerId, turn, kind, logText);
        var stream = RealtimeStreams.Entity(player.ShipEntityId);
        var emittedWave = new SignalWaveRecord
        {
            Id = waveId,
            SenderShipId = wave.SenderShipId,
            SenderPlayerId = wave.SenderPlayerId,
            Kind = wave.Kind,
            OriginX = wave.OriginX,
            OriginY = wave.OriginY,
            AngleStart = wave.AngleStart,
            AngleEnd = wave.AngleEnd,
            Speed = wave.Speed,
            MaxRadius = wave.MaxRadius,
            CurrentRadius = 0,
            Payload = wave.Payload,
            CreatedTurn = wave.CreatedTurn,
            EmittedAtUtc = wave.EmittedAtUtc,
        };
        realtime.Enqueue(stream, turn, RealtimeEventTypes.WaveEmitted,
            PolarRadarMapper.ToWaveDto(
                emittedWave, player.ShipEntityId, x, y, codec,
                timing.TickIntervalSeconds, emittedAt));
        if (ledger != null && energyCost > UInt128.Zero)
        {
            var fuel = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                player.ShipEntityId, world, ledger, properties, shipStats, fuelProfile,
                navRepo, antennaRepo, ct);
            if (fuel != null)
                realtime.Enqueue(stream, turn, RealtimeEventTypes.FuelUpdated, fuel);
        }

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
