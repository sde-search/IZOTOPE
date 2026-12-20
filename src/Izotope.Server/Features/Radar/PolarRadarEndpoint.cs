using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Radar;

/// <summary>Эгоцентричный полярный радар наблюдателя: GET /api/radar/polar?entityId=.</summary>
public static class PolarRadarEndpoint
{
    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapPolarRadarEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/radar/polar", HandleAsync);
        return app;
    }

    public static async Task<IResult> HandleAsync(
        HttpContext http,
        string? entityId,
        WorldRepository? world,
        RadarContactQuery? contactQuery,
        NavigationRepository? navRepo,
        AntennaRepository? antennaRepo,
        SignalWaveRepository? waveRepo,
        RadarEchoRepository? echoRepo,
        ExploredSectorRepository? exploredRepo,
        TurnStateRepository? turnRepo,
        RadarOptions options,
        RadarTimingOptions timing,
        GlyphCodec codec,
        ShipStatsProvider? shipStats,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (world == null || contactQuery == null || navRepo == null || antennaRepo == null
            || waveRepo == null || turnRepo == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

        var (entity, error) = await OwnedEntityRules.ResolveAsync(entityId, player, world, ct);
        if (error != null)
            return error;

        var shipId = entity!.Id;
        var serverUtc = DateTimeOffset.UtcNow;
        var turn = await turnRepo.GetCurrentTurnAsync(ct);
        var nextTickUtc = await turnRepo.GetNextTickUtcAsync(ct);
        var status = await navRepo.GetFullStatusAsync(shipId, ct);
        var x = status?.X ?? entity.X;
        var y = status?.Y ?? entity.Y;
        var mode = status?.Mode ?? "idle";
        var (antennaMode, antennaUntilTurn, antennaUntilUtc) = await antennaRepo.GetWithUtcAsync(shipId, ct);
        var online = AntennaTiming.IsOnline(antennaUntilTurn, antennaUntilUtc, turn, serverUtc);
        var listening = online && Hears(antennaMode);
        var stats = shipStats != null ? await shipStats.GetShipStatsAsync(shipId, ct) : null;
        var maxSpeed = stats?.MaxSpeed ?? 0;
        var targetGlyph = status != null && status.Mode == "target"
            ? codec.EncodeStable(status.TargetX, status.TargetY)
            : null;
        var remaining = RemainingDistance(status, x, y, maxSpeed);
        var estimatedTicks = RemainingTicks(status, x, y, maxSpeed);
        var observer = new PolarObserverDto
        {
            EntityId = shipId.ToString(CultureInfo.InvariantCulture),
            CurrentGlyph = codec.EncodeStable(x, y),
            InTransit = mode != "idle",
            CourseMode = mode,
            TargetGlyph = targetGlyph,
            HeadingDeg = status?.HeadingDeg,
            Speed = maxSpeed,
            MaxSpeed = maxSpeed,
            SpeedUnit = "ед./ч",
            RemainingDistance = remaining.ToString(CultureInfo.InvariantCulture),
            EstimatedArrivalUtc = estimatedTicks > 0
                ? serverUtc.AddSeconds((double)estimatedTicks * Math.Max(1, timing.TickIntervalSeconds))
                : null,
            Antenna = new PolarAntennaDto
            {
                Mode = antennaMode,
                Online = online,
                OfflineUntilTurn = antennaUntilTurn,
                Listening = listening,
                Exposed = Exposes(antennaMode),
            },
        };

        var contacts = await ContactsAsync(
            shipId, x, y, listening, player, turn, contactQuery, exploredRepo, codec,
            options, ct);
        var waves = WavesAsync(
            await waveRepo.GetActiveWavesAsync(ct), shipId, x, y, listening,
            codec, options, timing, serverUtc);
        var echoes = Echoes(
            echoRepo == null ? [] : await echoRepo.GetActiveForObserverAsync(shipId, ct),
            x, y, serverUtc);

        return Results.Ok(new PolarRadarSnapshotDto
        {
            ServerUtc = serverUtc,
            CurrentTurn = turn,
            NextTickUtc = nextTickUtc,
            TickIntervalSeconds = timing.TickIntervalSeconds,
            Observer = observer,
            PassiveRadius = options.PassiveRadius,
            Contacts = contacts,
            Waves = waves,
            Echoes = echoes,
        });
    }

    private static async Task<IReadOnlyList<PolarContactDto>> ContactsAsync(
        long shipId,
        long x,
        long y,
        bool listening,
        AuthenticatedPlayer player,
        long turn,
        RadarContactQuery query,
        ExploredSectorRepository? exploredRepo,
        GlyphCodec codec,
        RadarOptions options,
        CancellationToken ct)
    {
        if (!listening)
            return [];
        var box = await query.FindInBoxAsync(x, y, options.PassiveRadius, shipId, options.CandidateCap, ct);
        var heard = box
            .Where(c => RadarSweep.Hears(x, y, c.X, c.Y, options.PassiveRadius))
            .ToList();
        if (exploredRepo != null)
        {
            await exploredRepo.MarkManyExploredAsync(
                heard.Select(c => (c.X, c.Y)).ToList(), player.PlayerId, turn, ct);
        }

        return heard
            .Select(c =>
            {
                var (bearing, distance) = PolarProjection.Compute(x, y, c.X, c.Y);
                return new PolarContactDto
                {
                    Glyph = codec.EncodeStable(c.X, c.Y),
                    BearingDeg = bearing,
                    Distance = distance,
                    Explored = true,
                    Kind = RadarSweep.ContactKind(x, y, c.X, c.Y, c.TemplateName),
                };
            })
            .OrderBy(c => c.Distance)
            .ThenBy(c => c.BearingDeg)
            .Take(options.MaxContacts)
            .ToList();
    }

    private static IReadOnlyList<PolarWaveDto> WavesAsync(
        IReadOnlyList<SignalWaveRecord> all,
        long shipId,
        long x,
        long y,
        bool listening,
        GlyphCodec codec,
        RadarOptions options,
        RadarTimingOptions timing,
        DateTimeOffset anchorUtc)
    {
        var result = new List<PolarWaveDto>();
        var interval = Math.Max(1, timing.TickIntervalSeconds);
        foreach (var wave in all)
        {
            var isOwn = wave.SenderShipId == shipId;
            var (originBearing, originDistance) =
                PolarProjection.Compute(x, y, wave.OriginX, wave.OriginY);
            if (!isOwn)
            {
                if (!listening)
                    continue;
                if (originDistance > wave.CurrentRadius + options.PassiveRadius)
                    continue;
            }

            var remainingTicks = Math.Ceiling(
                Math.Max(0, wave.MaxRadius - wave.CurrentRadius) / (double)Math.Max(1, wave.Speed));
            result.Add(new PolarWaveDto
            {
                WaveId = wave.Id,
                Kind = wave.Kind,
                IsOwn = isOwn,
                OriginGlyph = codec.EncodeStable(wave.OriginX, wave.OriginY),
                OriginBearingDeg = originBearing,
                OriginDistance = originDistance,
                AngleStart = wave.AngleStart,
                AngleEnd = wave.AngleEnd,
                CurrentRadius = wave.CurrentRadius,
                MaxRadius = wave.MaxRadius,
                SpeedPerTick = wave.Speed,
                WaveSpeedUnitsPerSec = (double)wave.Speed / interval,
                EmittedAtUtc = wave.EmittedAtUtc,
                AnchorUtc = anchorUtc,
                ExpiresAtUtc = anchorUtc.AddSeconds(remainingTicks * interval),
            });
        }

        return result;
    }

    private static IReadOnlyList<PolarEchoDto> Echoes(
        IReadOnlyList<RadarEchoRecord> records,
        long x,
        long y,
        DateTimeOffset serverUtc) =>
        records
            .Where(echo => echo.ExpiresAtUtc > serverUtc)
            .Select(echo =>
            {
                var (bearing, distance) =
                    PolarProjection.Compute(x, y, echo.TargetX, echo.TargetY);
                return new PolarEchoDto
                {
                    EchoId = echo.Id,
                    WaveId = echo.WaveId,
                    Glyph = echo.TargetGlyph,
                    BearingDeg = bearing,
                    Distance = distance,
                    SignalStrength = Math.Clamp(echo.SignalStrengthPermille / 1000.0, 0.0, 1.0),
                    SignatureClass = echo.SignatureClass,
                    DetectedAtUtc = echo.DetectedAtUtc,
                    ExpiresAtUtc = echo.ExpiresAtUtc,
                };
            })
            .ToList();

    private static UInt128 RemainingDistance(
        ActiveCourseRecord? status,
        long x,
        long y,
        long speed)
    {
        if (status == null || status.Mode == "idle")
            return UInt128.Zero;
        if (status.Mode == "target")
            return IntegerMath.Sqrt(WaveGeometry.DistSq(x, y, status.TargetX, status.TargetY));
        return new UInt128(0, (ulong)Math.Max(0L, status.RemainingHours ?? 0))
            * (ulong)Math.Max(0L, speed);
    }

    private static long RemainingTicks(ActiveCourseRecord? status, long x, long y, long speed)
    {
        if (status == null || status.Mode == "idle" || speed <= 0)
            return 0;
        var distance = RemainingDistance(status, x, y, speed);
        return (long)(distance / (ulong)speed)
            + (distance % (ulong)speed == UInt128.Zero ? 0 : 1);
    }

    private static bool Hears(string mode) =>
        mode is "receive" or "radar-passive" or "radar-active";

    private static bool Exposes(string mode) =>
        mode is "transmit" or "radar-active";
}
