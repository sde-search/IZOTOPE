using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.Radar;

/// <summary>
/// Issue #112: скорость цели в микро-единицах/с для полярного прогноза.
/// Учитывает корабли в пути (overrides), орбиты и якоря (цепочка до 8 уровней).
/// </summary>
internal static class RadarMotionResolver
{
    private const int MaxAnchorDepth = 8;

    public static async Task<(long VxMicroPerSec, long VyMicroPerSec)> ResolveAsync(
        WorldRepository? world,
        WorldEntityRecord? entity,
        long entityId,
        long simSeconds,
        IReadOnlyDictionary<long, (long VxMicroPerSec, long VyMicroPerSec)>? overrides,
        CancellationToken ct)
    {
        var cache = new Dictionary<long, WorldEntityRecord>();
        if (entity != null)
            cache[entity.Id] = entity;
        return await ResolveOneAsync(world, cache, entityId, simSeconds, overrides, ct, 0);
    }

    public static async Task<Dictionary<long, (long VxMicroPerSec, long VyMicroPerSec)>> ResolveManyAsync(
        WorldRepository? world,
        IReadOnlyDictionary<long, WorldEntityRecord> entities,
        IReadOnlyDictionary<long, (long VxMicroPerSec, long VyMicroPerSec)>? overrides,
        long simSeconds,
        CancellationToken ct)
    {
        var cache = new Dictionary<long, WorldEntityRecord>(entities);
        var result = new Dictionary<long, (long VxMicroPerSec, long VyMicroPerSec)>();
        foreach (var id in entities.Keys)
            result[id] = await ResolveOneAsync(world, cache, id, simSeconds, overrides, ct, 0);
        return result;
    }

    private static async Task<(long VxMicroPerSec, long VyMicroPerSec)> ResolveOneAsync(
        WorldRepository? world,
        Dictionary<long, WorldEntityRecord> cache,
        long entityId,
        long simSeconds,
        IReadOnlyDictionary<long, (long VxMicroPerSec, long VyMicroPerSec)>? overrides,
        CancellationToken ct,
        int depth)
    {
        if (overrides != null && overrides.TryGetValue(entityId, out var overridden))
            return overridden;

        if (!cache.TryGetValue(entityId, out var entity))
        {
            if (world == null)
                return (0, 0);
            var rows = await world.GetMotionRowsByIdsAsync([entityId], ct);
            entity = rows.FirstOrDefault();
            if (entity == null)
                return (0, 0);
            cache[entityId] = entity;
        }

        if (OrbitStateJson.TryRead(entity.State, out var orbit) && orbit != null)
            return PolarMotionMath.OrbitVelocity(orbit, simSeconds);

        if (depth < MaxAnchorDepth
            && AnchorStateJson.TryRead(entity.State, out var anchor)
            && anchor != null)
            return await ResolveOneAsync(world, cache, anchor.EntityId, simSeconds, overrides, ct, depth + 1);

        return (0, 0);
    }
}
