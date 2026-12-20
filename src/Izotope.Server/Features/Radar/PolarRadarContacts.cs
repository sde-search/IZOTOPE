using System.Globalization;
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
internal static class PolarRadarContacts
{
    public static async Task<IReadOnlyList<PolarContactDto>> BuildAsync(
        WorldRepository? world,
        RadarContactQuery query,
        ExploredSectorRepository? exploredRepo,
        PlayerDiscoveryRepository? discoveryRepo,
        RadarOptions options,
        GlyphCodec codec,
        AuthenticatedPlayer player,
        long shipId,
        long x,
        long y,
        bool listening,
        long turn,
        CancellationToken ct)
    {
        var result = new List<PolarContactDto>();
        var seen = new HashSet<long> { shipId };

        await AddOwnAsync(result, seen, world, player, codec, x, y, ct);
        await AddChartedAsync(result, seen, discoveryRepo, player, codec, x, y, ct);
        if (listening)
            await AddPassiveAsync(result, seen, query, exploredRepo, options, codec, player, shipId, x, y, turn, ct);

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
        WorldRepository? world,
        AuthenticatedPlayer player,
        GlyphCodec codec,
        long x,
        long y,
        CancellationToken ct)
    {
        if (world == null)
            return;

        var owned = await world.GetOwnedEntitiesAsync(player.PlayerId, player.ShipEntityId, ct);
        foreach (var entity in owned)
        {
            if (!seen.Add(entity.Id))
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, entity.X, entity.Y);
            result.Add(new PolarContactDto
            {
                EntityId = entity.Id.ToString(CultureInfo.InvariantCulture),
                Glyph = codec.EncodeStable(entity.X, entity.Y),
                BearingDeg = bearing,
                Distance = distance,
                Explored = true,
                Kind = entity.TemplateName,
                Source = "own",
            });
        }
    }

    private static async Task AddChartedAsync(
        List<PolarContactDto> result,
        HashSet<long> seen,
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
        foreach (var record in discovered)
        {
            if (!seen.Add(record.EntityId))
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, record.TargetX, record.TargetY);
            var glyph = string.IsNullOrWhiteSpace(record.TargetGlyph)
                ? codec.EncodeStable(record.TargetX, record.TargetY)
                : record.TargetGlyph;
            result.Add(new PolarContactDto
            {
                EntityId = record.EntityId.ToString(CultureInfo.InvariantCulture),
                Glyph = glyph,
                BearingDeg = bearing,
                Distance = distance,
                Explored = true,
                Kind = record.EntityKind,
                Source = "charted",
            });
        }
    }

    private static async Task AddPassiveAsync(
        List<PolarContactDto> result,
        HashSet<long> seen,
        RadarContactQuery query,
        ExploredSectorRepository? exploredRepo,
        RadarOptions options,
        GlyphCodec codec,
        AuthenticatedPlayer player,
        long shipId,
        long x,
        long y,
        long turn,
        CancellationToken ct)
    {
        var radius = Math.Max(0L, options.NearPassiveRadius);
        var box = await query.FindInBoxAsync(x, y, radius, shipId, options.CandidateCap, ct);
        var heard = box
            .Where(c => RadarSweep.Hears(x, y, c.X, c.Y, radius))
            .ToList();
        if (exploredRepo != null && heard.Count > 0)
        {
            await exploredRepo.MarkManyExploredAsync(
                heard.Select(c => (c.X, c.Y)).ToList(), player.PlayerId, turn, ct);
        }

        foreach (var c in heard)
        {
            if (!seen.Add(c.Id))
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, c.X, c.Y);
            result.Add(new PolarContactDto
            {
                EntityId = c.Id.ToString(CultureInfo.InvariantCulture),
                Glyph = codec.EncodeStable(c.X, c.Y),
                BearingDeg = bearing,
                Distance = distance,
                Explored = true,
                Kind = RadarSweep.ContactKind(x, y, c.X, c.Y, c.TemplateName),
                Source = "passive",
            });
        }
    }
}
