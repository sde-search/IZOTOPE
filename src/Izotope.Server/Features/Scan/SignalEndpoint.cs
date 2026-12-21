using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Scan;

/// <summary>
/// Физические волны: POST /api/scan/pulse, POST /api/scan/chat, GET /api/scan/waves.
/// Импульс сканера списывает Protium (101) → Slag (216) строго из трюма (Issue #71);
/// чат использует прежний общий путь расхода топлива.
/// Характеристики сканера (ScannerSpec) и скорость корабля берутся из дерева слотов.
/// </summary>
public static partial class SignalEndpoint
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
            ScannerCargoFuelService scannerFuel,
            CancellationToken ct) =>
        {
            return await LaunchWaveAsync(
                http, req, "scan_pulse",
                navRepo, antennaRepo, turns, waves, eventsRepo, options, timing,
                shipStats, fuelProfile, world, properties, codec, gate, realtime, tracker, ct,
                scannerFuel);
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
}
