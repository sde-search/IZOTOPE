using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Radar;

/// <summary>
/// Контакты полярного радара при строгом тумане войны:
/// only own (свои объекты) + charted (player_discovered_entities) + passive (вплотную).
/// Необнаруженные звёзды и планеты сюда не попадают.
/// </summary>
internal static partial class PolarRadarContacts
{
    public static async Task<IReadOnlyList<PolarContactDto>> BuildAsync(
        WorldRepository? world,
        RadarContactQuery query,
        ExploredSectorRepository? exploredRepo,
        PlayerDiscoveryRepository? discoveryRepo,
        NavigationRepository? navRepo,
        RadarOptions options,
        GlyphCodec codec,
        AuthenticatedPlayer player,
        long shipId,
        long x,
        long y,
        bool listening,
        long turn,
        long simSeconds,
        DateTimeOffset motionValidUntilUtc,
        (long VxMicroPerSec, long VyMicroPerSec) observerVelocity,
        CancellationToken ct)
    {
        var result = new List<PolarContactDto>();
        var seen = new HashSet<long> { shipId };
        var ownVelocities = new Dictionary<long, (long VxMicroPerSec, long VyMicroPerSec)>();

        await AddOwnAsync(result, seen, ownVelocities, world, navRepo, player, codec, x, y, ct);
        await AddChartedAsync(result, seen, world, discoveryRepo, player, codec, x, y, ct);
        if (listening)
            await AddPassiveAsync(result, seen, query, navRepo, exploredRepo, options, codec, player, shipId, x, y, turn, ct);
        await AddMotionAsync(
            result, ownVelocities, world, x, y, simSeconds, motionValidUntilUtc, observerVelocity, ct);

        return result
            .OrderBy(c => c.Distance)
            .ThenBy(c => c.BearingDeg)
            .ThenBy(c => c.EntityId, StringComparer.Ordinal)
            .Take(options.MaxContacts)
            .ToList();
    }

    private static async Task AddOwnAsync(
        List<PolarContactDto> result,
        HashSet<long> seen,
        Dictionary<long, (long VxMicroPerSec, long VyMicroPerSec)> ownVelocities,
        WorldRepository? world,
        NavigationRepository? navRepo,
        AuthenticatedPlayer player,
        GlyphCodec codec,
        long x,
        long y,
        CancellationToken ct)
    {
        if (world == null)
            return;

        var owned = await world.GetOwnedEntitiesAsync(player.PlayerId, player.ShipEntityId, ct);
        var nav = navRepo == null
            ? new Dictionary<long, ActiveCourseRecord>()
            : await navRepo.GetDetailsByShipIdsAsync(owned.Select(entity => entity.Id).ToList(), ct);
        foreach (var entity in owned)
        {
            if (!seen.Add(entity.Id))
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, entity.X, entity.Y);
            var visual = VisualFor(entity.TemplateName, entity.Id);
            var status = nav.GetValueOrDefault(entity.Id);
            var mode = status?.Mode ?? "idle";
            var inTransit = status != null && mode != "idle";
            var velocity = (VxMicroPerSec: 0L, VyMicroPerSec: 0L);
            if (inTransit && status != null && status.Speed > 0)
            {
                velocity = mode == "heading" && status.HeadingDeg.HasValue
                    ? PolarMotionMath.HeadingVelocity(status.HeadingDeg.Value, status.Speed)
                    : PolarMotionMath.VectorVelocity(
                        status.TargetX - entity.X, status.TargetY - entity.Y, status.Speed);
            }
            ownVelocities[entity.Id] = velocity;
            result.Add(new PolarContactDto
            {
                EntityId = entity.Id.ToString(CultureInfo.InvariantCulture),
                Glyph = codec.EncodeEntity(entity.Id),
                BearingDeg = bearing,
                Distance = distance,
                Explored = true,
                Kind = entity.TemplateName,
                Source = "own",
                Name = NameOrNull(entity.DisplayName),
                PrimaryColor = visual.PrimaryHex,
                AccentColor = visual.AccentHex,
                HasRings = visual.HasRings,
                InTransit = inTransit,
                CourseMode = mode,
                HeadingDeg = inTransit ? PolarRadarEndpoint.ResolveHeadingDeg(status, status!.X, status.Y) : null,
                TargetGlyph = inTransit && mode == "target" && status != null
                    ? codec.EncodeStable(status.TargetX, status.TargetY)
                    : null,
                Speed = inTransit ? status!.Speed : 0,
            });
        }
    }

    private static async Task AddChartedAsync(
        List<PolarContactDto> result,
        HashSet<long> seen,
        WorldRepository? world,
        PlayerDiscoveryRepository? discoveryRepo,
        AuthenticatedPlayer player,
        GlyphCodec codec,
        long x,
        long y,
        CancellationToken ct)
    {
        if (discoveryRepo == null)
            return;

        var discovered = await discoveryRepo.GetForPlayerAsync(player.PlayerId, ct);
        var names = world == null
            ? new Dictionary<long, string>()
            : await world.GetDisplayNamesByIdsAsync(discovered.Select(r => r.EntityId).ToList(), ct);
        foreach (var record in discovered)
        {
            if (!seen.Add(record.EntityId))
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, record.TargetX, record.TargetY);
            var glyph = codec.EncodeEntity(record.EntityId);
            var visual = VisualFor(record.EntityKind, record.EntityId);
            result.Add(new PolarContactDto
            {
                EntityId = record.EntityId.ToString(CultureInfo.InvariantCulture),
                Glyph = glyph,
                BearingDeg = bearing,
                Distance = distance,
                Explored = true,
                Kind = record.EntityKind,
                Source = "charted",
                Name = NameOrNull(names.GetValueOrDefault(record.EntityId)),
                PrimaryColor = visual.PrimaryHex,
                AccentColor = visual.AccentHex,
                HasRings = visual.HasRings,
            });
        }
    }

    private static EntityVisualDescriptor VisualFor(string templateName, long entityId)
    {
        var mapKind = EntityTemplates.GetMapKind(templateName);
        return EntityIconRecipe.Describe(mapKind, entityId);
    }

    private static string? NameOrNull(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : name.Trim();
}
