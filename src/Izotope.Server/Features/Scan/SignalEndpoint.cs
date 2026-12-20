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
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            return await LaunchWaveAsync(
                http, req, "scan_pulse",
                navRepo, antennaRepo, turns, waves, eventsRepo, options, timing,
                shipStats, fuelProfile, world, properties, codec, gate, realtime, tracker, ct);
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
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Message))
                return Results.BadRequest(new { error = "Текст сообщения пуст" });
            if (req.Message.Length > 280)
                return Results.BadRequest(new { error = "Сообщение слишком длинное (макс. 280 символов)" });

            return await LaunchWaveAsync(
                http, req, "chat_message",
                navRepo, antennaRepo, turns, waves, eventsRepo, options, timing,
                shipStats, fuelProfile, world, properties, codec, gate, realtime, tracker, ct);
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

    /// <summary>
    /// Скорость волны для записи в signal_waves. В realtime импульс летит 300–600 ед./с
    /// (в БД хранится в ед./ч: speedPerSec × 3600); в hourly — прежние ед./ч.
    /// </summary>
    public static long ResolveWaveSpeedPerHour(
        long baseSignalSpeedPerHour,
        RadarOptions options,
        out long speedPerSec)
    {
        var realtime = !string.Equals(options.SimulationMode, "hourly", StringComparison.OrdinalIgnoreCase);
        if (!realtime)
        {
            speedPerSec = Math.Max(0, baseSignalSpeedPerHour) / 3600;
            return Math.Max(1L, baseSignalSpeedPerHour);
        }

        var min = Math.Max(1L, options.WaveRealtimeMinSpeedUnitsPerSec);
        var mult = Math.Max(1L, options.WaveRealtimeSpeedMultiplier);
        var baseSpeed = Math.Max(1L, baseSignalSpeedPerHour);
        var scaled = baseSpeed > long.MaxValue / mult ? long.MaxValue : baseSpeed * mult;
        speedPerSec = Math.Max(min, scaled);
        Int128 perHour = (Int128)speedPerSec * 3600;
        return perHour > long.MaxValue ? long.MaxValue : (long)perHour;
    }

    public static async Task<IResult> LaunchWaveAsync(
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
        ActiveEntityTracker? tracker,
        CancellationToken ct)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();

        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        var targetId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(req.EntityId))
        {
            if (world == null)
                return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
            var (entity, error) = await OwnedEntityRules.ResolveAsync(req.EntityId, player, world, ct);
            if (error != null)
                return error;
            targetId = entity!.Id;
        }

        using var lease = await gate.AcquireAsync(targetId, ct);
        var status = await navRepo.GetStatusAsync(targetId);
        if (status == null)
            return Results.NotFound(new { error = "Корабль не найден" });

        var (x, y, _, _, _) = status.Value;
        var (mode, untilTurn, untilUtc) = await antennaRepo.GetWithUtcAsync(targetId, ct);
        var turn = await turns.GetCurrentTurnAsync();
        var nowUtc = DateTimeOffset.UtcNow;
        if (!AntennaTiming.IsOnline(untilTurn, untilUtc, turn, nowUtc))
            return Results.Conflict(new { error = $"Антенна на перестройке до хода #{untilTurn}" });

        if (mode != "transmit" && mode != "radar-active")
            return Results.Conflict(new { error = "Для передачи нужен режим антенны «Передача» или «Импульс»" });

        var width = WaveGeometry.SectorWidth(req.AngleStart, req.AngleEnd);
        if (width < Math.Max(1, options.MinSectorDeg) && width < 360)
        {
            return Results.BadRequest(new
            {
                error = $"Ширина сектора {width}° меньше минимальной {options.MinSectorDeg}°.",
            });
        }

        var stats = await shipStats.GetShipStatsAsync(targetId, ct);
        var spec = stats.ScannerSpec;
        var baseShipSpeed = stats.MaxSpeed;
        var baseSignalSpeed = ScannerPhysics.ComputeSignalSpeed(baseShipSpeed, spec);
        var speed = ResolveWaveSpeedPerHour(baseSignalSpeed, options, out var speedPerSec);
        var maxRange = ScannerPowerMath.ComputeBeamRange(
            options.BaseRange360, width, options.ScannerPowerPercent, options.MaxBeamRange);
        var profile = await fuelProfile.GetAsync(targetId, ct);
        var settings = profile.Settings;
        var energyCost = ScannerPhysics.ComputePulseEnergyCost(spec, FuelMath.PulseCost(settings));
        var burnLedger = new LedgerId(settings.BurnSubstance);
        var wasteLedger = new LedgerId(settings.WasteSubstance);

        var ledger = http.RequestServices.GetService<ILedgerService>();
        if (ledger != null && energyCost > UInt128.Zero)
        {
            var shipEid = new EntityId((ulong)targetId);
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
            SenderShipId = targetId,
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
            RadiusRemainder = 0,
        };
        var waveId = await waves.CreateWaveAsync(wave);
        tracker?.Add(targetId, ActiveFlags.HasWave);

        var sectorLabel = width >= 360 ? "360° (круг)" : $"{req.AngleStart}°–{req.AngleEnd}° (ширина {width}°)";
        var speedLabel = string.Equals(options.SimulationMode, "hourly", StringComparison.OrdinalIgnoreCase)
            ? $"{baseSignalSpeed} ед./ч"
            : $"{speedPerSec} ед./с";
        var logText = kind == "chat_message"
            ? $"Отправлено сообщение в сектор {sectorLabel} (дальность {maxRange}, скорость {speedLabel}): «{req.Message.Trim()}»"
            : $"Запущен импульс сканера в сектор {sectorLabel} (дальность {maxRange}, скорость {speedLabel}, эхо вернётся по мере отражения)";
        await eventsRepo.AppendAsync(player.PlayerId, turn, kind, logText);
        var stream = RealtimeStreams.Entity(targetId);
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
                emittedWave, targetId, x, y, codec,
                timing.TickIntervalSeconds, emittedAt));
        if (ledger != null && energyCost > UInt128.Zero)
        {
            var fuel = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                targetId, world, ledger, properties, shipStats, fuelProfile,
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
            scannerPowerPercent = options.ScannerPowerPercent,
            speed,
            speedPerSec,
            maxRadius = maxRange,
            energyCostStub = energyCost.ToString(),
        });
    }
}
