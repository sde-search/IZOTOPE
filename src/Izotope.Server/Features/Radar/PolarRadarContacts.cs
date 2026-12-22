using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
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
        CancellationToken ct,
        string scope = "system")
    {
        var result = new List<PolarContactDto>();
        var seen = new HashSet<long> { shipId };

        await AddOwnAsync(result, seen, world, navRepo, player, codec, x, y, ct);
        await AddChartedAsync(result, seen, world, discoveryRepo, player, codec, x, y, ct);
        if (listening)
            await AddPassiveAsync(result, seen, query, navRepo, exploredRepo, options, codec, player, shipId, x, y, turn, ct);

        var ordered = result
            .OrderBy(c => c.Distance)
            .ThenBy(c => c.BearingDeg)
            .ThenBy(c => c.EntityId, StringComparer.Ordinal)
            .ToList();
        if (!string.Equals(scope, "galaxy", StringComparison.OrdinalIgnoreCase))
            return ordered.Take(options.MaxContacts).ToList();

        var limit = Math.Max(1, options.GalaxyMaxContacts);
        var priority = ordered
            .Where(c => string.Equals(c.Source, "own", StringComparison.Ordinal)
                || (string.Equals(c.Source, "charted", StringComparison.Ordinal)
                    && string.Equals(c.Kind, EntityTemplates.Star, StringComparison.Ordinal)))
            .ToList();
        var rest = ordered
            .Where(c => !string.Equals(c.Source, "own", StringComparison.Ordinal)
                && !(string.Equals(c.Source, "charted", StringComparison.Ordinal)
                    && string.Equals(c.Kind, EntityTemplates.Star, StringComparison.Ordinal)))
            .ToList();
        var selected = new List<PolarContactDto>(Math.Min(limit, ordered.Count));
        selected.AddRange(priority.Take(limit));
        if (selected.Count < limit)
            selected.AddRange(rest.Take(limit - selected.Count));
        return selected
            .OrderBy(c => c.Distance)
            .ThenBy(c => c.BearingDeg)
            .ThenBy(c => c.EntityId, StringComparer.Ordinal)
            .ToList();
    }

    private static async Task AddOwnAsync(
        List<PolarContactDto> result,
        HashSet<long> seen,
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
            if (string.Equals(entity.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal)
                && entity.ParentEntityId != null)
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, entity.X, entity.Y);
            var visual = VisualFor(entity.TemplateName, entity.Id);
            var status = nav.GetValueOrDefault(entity.Id);
            var mode = status?.Mode ?? "idle";
            var inTransit = status != null && mode != "idle";
            result.Add(new PolarContactDto
            {
                EntityId = entity.Id.ToString(CultureInfo.InvariantCulture),
                Glyph = codec.EncodeStable(entity.X, entity.Y),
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
        var liveEntities = world == null || discovered.Count == 0
            ? []
            : await world.GetEntitiesWithSlotsByIdsAsync(discovered.Select(r => r.EntityId).ToList(), ct);
        var liveById = liveEntities.ToDictionary(entity => entity.Id);
        foreach (var record in discovered)
        {
            if (!seen.Add(record.EntityId))
                continue;
            liveById.TryGetValue(record.EntityId, out var live);
            var tx = live?.X ?? record.TargetX;
            var ty = live?.Y ?? record.TargetY;
            var (bearing, distance) = PolarProjection.Compute(x, y, tx, ty);
            var glyph = live != null
                ? codec.EncodeStable(tx, ty)
                : (string.IsNullOrWhiteSpace(record.TargetGlyph)
                    ? codec.EncodeStable(tx, ty)
                    : record.TargetGlyph);
            var visual = VisualFor(record.EntityKind, record.EntityId);
            var orbit = live != null && MiningMath.IsPlanet(live.TemplateName)
                ? OrbitInfoDto.TryCreate(live.State)
                : null;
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
                Orbit = orbit,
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
