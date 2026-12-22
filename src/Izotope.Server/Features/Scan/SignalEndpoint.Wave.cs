using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Scan;

public static partial class SignalEndpoint
{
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
        CancellationToken ct,
        ScannerCargoFuelService? scannerFuel = null,
        InterstellarScanService? interstellarScan = null)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();

        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        var requestedMode = string.IsNullOrWhiteSpace(req.Mode)
            ? "system"
            : req.Mode.Trim().ToLowerInvariant();
        if (requestedMode is not ("system" or "interstellar"))
            return Results.BadRequest(new { error = "mode: ожидается system или interstellar." });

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

        var interstellar = kind == "scan_pulse" && requestedMode == "interstellar";
        var waveKind = interstellar ? "interstellar_scan" : kind;
        using var lease = await gate.AcquireAsync(targetId, ct);
        InterstellarScanService.Profile? scanProfile = null;
        if (interstellar)
        {
            interstellarScan ??= http.RequestServices.GetService<InterstellarScanService>()
                ?? new InterstellarScanService(world, properties, shipStats, scannerFuel);
            scanProfile = await interstellarScan.GetProfileAsync(targetId, ct);
            if (!scanProfile.Available)
            {
                return Results.Json(new
                {
                    code = "no_interstellar_scanner",
                    error = "У объекта нет модуля межзвёздного сканирования",
                }, statusCode: StatusCodes.Status403Forbidden);
            }
        }

        var status = await navRepo.GetStatusAsync(targetId);
        if (status == null)
            return Results.NotFound(new { error = "Корабль не найден" });
        if (interstellar)
        {
            var fullStatus = await navRepo.GetFullStatusAsync(targetId, ct);
            if (fullStatus != null && !string.Equals(fullStatus.Mode, "idle", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Conflict(new
                {
                    code = "interstellar_requires_idle",
                    error = "Межзвёздное сканирование возможно только на стоянке",
                });
            }
        }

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

        if (kind == "scan_pulse")
        {
            var activeScan = await waves.GetActiveScanAsync(
                targetId, nowUtc, turn, timing.TickIntervalSeconds, ct);
            if (activeScan.Active)
            {
                return Results.Conflict(new
                {
                    error = "Сканирование уже выполняется",
                    code = "scan_in_progress",
                    activeWaveId = activeScan.WaveId,
                    expiresAtUtc = activeScan.ExpiresAtUtc,
                });
            }
        }

        var stats = await shipStats.GetShipStatsAsync(targetId, ct);
        var spec = stats.ScannerSpec;
        long speed;
        long speedPerSec;
        long maxRange;
        if (interstellar)
        {
            var settings = scanProfile!.Settings;
            speedPerSec = settings.WaveSpeedUnitsPerSec;
            speed = InterstellarScanMath.WaveSpeedPerHour(settings);
            maxRange = InterstellarScanMath.ComputeBeamRange(settings, width);
        }
        else
        {
            var baseSignalSpeed = ScannerPhysics.ComputeSignalSpeed(stats.MaxSpeed, spec);
            speed = ResolveWaveSpeedPerHour(baseSignalSpeed, options, out speedPerSec);
            maxRange = ScannerPowerMath.ComputeBeamRange(
                options.BaseRange360, width, options.ScannerPowerPercent, options.MaxBeamRange);
        }

        var fuelProfileData = await fuelProfile.GetAsync(targetId, ct);
        var settingsForFuel = fuelProfileData.Settings;
        var ledger = http.RequestServices.GetService<ILedgerService>();
        ChargeOutcome charged;
        if (interstellar)
        {
            interstellarScan ??= http.RequestServices.GetService<InterstellarScanService>()
                ?? new InterstellarScanService(world, properties, shipStats, scannerFuel);
            charged = await ChargeInterstellarAsync(
                http, player, idem, targetId, scanProfile!, interstellarScan,
                world, properties, shipStats, fuelProfile, scannerFuel, ledger, ct);
        }
        else
        {
            charged = await ChargeScanAsync(
                http, kind, player, idem, targetId, spec, settingsForFuel,
                world, properties, shipStats, fuelProfile, scannerFuel, ledger, ct);
        }
        if (charged.Error != null)
            return charged.Error;

        var energyCost = charged.Cost;
        var emittedAt = DateTimeOffset.UtcNow;
        var wave = new SignalWaveRecord
        {
            SenderShipId = targetId,
            SenderPlayerId = player.PlayerId,
            Kind = waveKind,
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
        var speedLabel = interstellar
            ? $"{speedPerSec} ед./с"
            : string.Equals(options.SimulationMode, "hourly", StringComparison.OrdinalIgnoreCase)
                ? $"{speed} ед./ч"
                : $"{speedPerSec} ед./с";
        var logText = kind == "chat_message"
            ? $"Отправлено сообщение в сектор {sectorLabel} (дальность {maxRange}, скорость {speedLabel}): «{req.Message.Trim()}»"
            : interstellar
                ? $"Запущен межзвёздный импульс сканера в сектор {sectorLabel} (дальность {maxRange}, скорость {speedLabel})"
                : $"Запущен импульс сканера в сектор {sectorLabel} (дальность {maxRange}, скорость {speedLabel}, эхо вернётся по мере отражения)";
        await eventsRepo.AppendAsync(player.PlayerId, turn, waveKind, logText);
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
            var fuelEntityId = charged.FuelPayerEntityId ?? targetId;
            var fuel = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                fuelEntityId, world, ledger, properties, shipStats, fuelProfile,
                navRepo, antennaRepo, ct);
            if (fuel != null)
                realtime.Enqueue(RealtimeStreams.Entity(fuelEntityId), turn, RealtimeEventTypes.FuelUpdated, fuel);
        }

        return BuildWaveResult(
            waveKind, waveId, req.AngleStart, req.AngleEnd, width,
            options.ScannerPowerPercent, speed, speedPerSec, maxRange,
            energyCost, charged.CargoProtiumAfter,
            charged.FuelPayerEntityId, charged.ResourceSource);
    }
}
