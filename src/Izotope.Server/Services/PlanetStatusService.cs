using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>Пакетное вычисление planetStatus/planetId/planetName без сырых координат и N+1.</summary>
public sealed class PlanetStatusService
{
    public async Task<PlanetStatusInfo> ResolveAsync(
        WorldRepository world,
        WorldEntityRecord entity,
        CancellationToken ct = default)
    {
        var map = await ResolveBatchAsync(world, [entity], ct);
        return map.TryGetValue(entity.Id, out var info) ? info : PlanetStatusInfo.Space;
    }

    public async Task<IReadOnlyDictionary<long, PlanetStatusInfo>> ResolveBatchAsync(
        WorldRepository world,
        IReadOnlyList<WorldEntityRecord> entities,
        CancellationToken ct = default)
    {
        var result = new Dictionary<long, PlanetStatusInfo>();
        if (entities.Count == 0)
            return result;

        var landed = new Dictionary<long, long>();
        var anchors = new Dictionary<long, AnchorSpec>();
        var planetIds = new HashSet<long>();
        foreach (var entity in entities)
        {
            if (LandedStateJson.TryRead(entity.State, out var planetId) && planetId.HasValue)
            {
                landed[entity.Id] = planetId.Value;
                planetIds.Add(planetId.Value);
                continue;
            }
            if (AnchorStateJson.TryRead(entity.State, out var anchor) && anchor != null)
            {
                anchors[entity.Id] = anchor;
                planetIds.Add(anchor.EntityId);
            }
        }

        var planets = planetIds.Count == 0
            ? new Dictionary<long, WorldEntityRecord>()
            : (await world.GetEntitiesWithSlotsByIdsAsync(planetIds.ToList(), ct))
                .ToDictionary(planet => planet.Id);

        var nearPoints = new List<(long Id, long X, long Y)>();
        foreach (var entity in entities)
        {
            if (landed.ContainsKey(entity.Id))
                continue;
            if (anchors.TryGetValue(entity.Id, out var anchor)
                && planets.TryGetValue(anchor.EntityId, out var anchoredPlanet)
                && MiningMath.IsPlanet(anchoredPlanet.TemplateName))
                continue;
            nearPoints.Add((entity.Id, entity.X, entity.Y));
        }
        var nearest = nearPoints.Count == 0
            ? new Dictionary<long, (long PlanetId, string? Name)>()
            : await world.FindNearestPlanetsInOrbitAsync(
                nearPoints, PlanetLandingMath.OrbitRadius, ct);

        foreach (var entity in entities)
        {
            if (landed.TryGetValue(entity.Id, out var landedPlanetId))
            {
                planets.TryGetValue(landedPlanetId, out var landedPlanet);
                result[entity.Id] = new PlanetStatusInfo(
                    "landed", landedPlanetId, NameOf(landedPlanet));
                continue;
            }
            if (anchors.TryGetValue(entity.Id, out var anchor)
                && planets.TryGetValue(anchor.EntityId, out var planet)
                && MiningMath.IsPlanet(planet.TemplateName))
            {
                result[entity.Id] = new PlanetStatusInfo("orbit", planet.Id, NameOf(planet));
                continue;
            }
            if (nearest.TryGetValue(entity.Id, out var near))
            {
                result[entity.Id] = new PlanetStatusInfo("orbit", near.PlanetId, near.Name);
                continue;
            }
            result[entity.Id] = PlanetStatusInfo.Space;
        }

        return result;
    }

    private static string? NameOf(WorldEntityRecord? planet)
    {
        if (planet == null || string.IsNullOrWhiteSpace(planet.DisplayName))
            return null;
        return planet.DisplayName.Trim();
    }
}
