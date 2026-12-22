using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Civilization;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Naming;

namespace Izotope.Genesis;

/// <summary>
/// Детерминированный отбор NPC-цивилизаций: ~10% звёзд (space) и ~10% планет
/// систем без звёздной цивилизации (planet). Отдельные сущности без массы и счетов.
/// </summary>
// Issue #83: привязка NPC-цивилизаций при Genesis (NPC-1).
// Issue #84: портреты, видимость в радаре/карте и UI цивилизаций отложены в NPC-2/NPC-7.
public static class GenesisCivilizations
{
    // Issue #83: создаёт сущности Civilization, профили и отмечает планеты звёздных систем.
    public static CivilizationGenesisResult Bind(
        GenesisConfig config,
        IReadOnlyList<WorldEntityRecord> entities)
    {
        if (entities.Count == 0)
            return new CivilizationGenesisResult();

        var stars = entities
            .Where(entity => entity.TemplateName == EntityTemplates.Star)
            .OrderBy(entity => entity.Id)
            .ToList();
        var planets = entities
            .Where(entity => MiningMath.IsPlanet(entity.TemplateName))
            .OrderBy(entity => entity.Id)
            .ToList();

        var starIds = stars.Select(star => star.Id).ToHashSet();
        var nextId = entities.Max(entity => entity.Id) + 1;
        var created = new List<WorldEntityRecord>();
        var profiles = new List<CivilizationProfileRecord>();
        var spaceCivByStar = new Dictionary<long, WorldEntityRecord>();
        var planetStates = new Dictionary<long, string>();
        var spaceCount = 0;
        var planetCount = 0;

        foreach (var star in stars)
        {
            if (!CivilizationPlacement.IsSpaceCivilization(config.Seed, new EntityId((ulong)star.Id)))
                continue;

            var id = nextId++;
            var name = IdNameGenerator.Generate(id, NameKind.Player);
            // Issue #83: сущность-цивилизация без массы, счетов и игрока-владельца.
            var entity = new WorldEntityRecord
            {
                Id = id,
                TemplateName = EntityTemplates.Civilization,
                DisplayName = name,
                X = star.X,
                Y = star.Y,
                SlotsJson = "{}",
                ParentEntityId = star.Id,
                BlueprintId = null,
                Properties = [],
                State = CivilizationStateJson.Create(CivilizationStateJson.KindSpace, star.Id, 0),
                ControllerPlayerId = null,
            };
            created.Add(entity);
            spaceCivByStar[star.Id] = entity;
            spaceCount++;
            profiles.Add(ProfileOf(entity, star.Id, CivilizationStateJson.KindSpace, name));
        }

        foreach (var planet in planets)
        {
            var starId = ResolveStarId(planet, stars, starIds);
            if (spaceCivByStar.TryGetValue(starId, out var spaceCiv))
            {
                planetStates[planet.Id] = CivilizationStateJson.MarkOwner(
                    planet.State, CivilizationStateJson.KindSpace, spaceCiv.Id);
                continue;
            }

            if (!CivilizationPlacement.HasPlanetCivilization(config.Seed, new EntityId((ulong)planet.Id)))
                continue;

            var id = nextId++;
            var name = IdNameGenerator.Generate(id, NameKind.Player);
            var entity = new WorldEntityRecord
            {
                Id = id,
                TemplateName = EntityTemplates.Civilization,
                DisplayName = name,
                X = planet.X,
                Y = planet.Y,
                SlotsJson = "{}",
                ParentEntityId = planet.Id,
                BlueprintId = null,
                Properties = [],
                State = CivilizationStateJson.Create(CivilizationStateJson.KindPlanet, planet.Id, 0),
                ControllerPlayerId = null,
            };
            created.Add(entity);
            planetCount++;
            profiles.Add(ProfileOf(entity, planet.Id, CivilizationStateJson.KindPlanet, name));
        }

        var all = new List<WorldEntityRecord>(entities.Count + created.Count);
        foreach (var entity in entities)
        {
            all.Add(planetStates.TryGetValue(entity.Id, out var state)
                ? WithState(entity, state)
                : entity);
        }
        all.AddRange(created);

        return new CivilizationGenesisResult
        {
            All = all,
            Entities = created,
            Profiles = profiles,
            SpaceCount = spaceCount,
            PlanetCount = planetCount,
        };
    }

    private static long ResolveStarId(
        WorldEntityRecord planet,
        IReadOnlyList<WorldEntityRecord> stars,
        HashSet<long> starIds)
    {
        if (planet.ParentEntityId is { } parent && starIds.Contains(parent))
            return parent;

        if (stars.Count == 0)
            return -1;

        long? bestId = null;
        var bestDistance = UInt128.MaxValue;
        foreach (var star in stars)
        {
            var distance = MiningMath.DistanceSquared(planet.X, planet.Y, star.X, star.Y);
            if (bestId == null
                || distance < bestDistance
                || (distance == bestDistance && star.Id < bestId.Value))
            {
                bestDistance = distance;
                bestId = star.Id;
            }
        }
        return bestId ?? -1;
    }

    private static CivilizationProfileRecord ProfileOf(
        WorldEntityRecord entity,
        long hostEntityId,
        string kind,
        string name) => new()
    {
        EntityId = entity.Id,
        HostEntityId = hostEntityId,
        Kind = kind,
        Name = name,
        PersonaText = null,
        PersonaJson = null,
        PromptVersion = 1,
        CreatedTurn = 0,
        OwnerPlayerId = null,
    };

    private static WorldEntityRecord WithState(WorldEntityRecord entity, string state) => new()
    {
        Id = entity.Id,
        TemplateName = entity.TemplateName,
        DisplayName = entity.DisplayName,
        X = entity.X,
        Y = entity.Y,
        SlotsJson = entity.SlotsJson,
        ParentEntityId = entity.ParentEntityId,
        BlueprintId = entity.BlueprintId,
        Properties = entity.Properties,
        State = state,
        ControllerPlayerId = entity.ControllerPlayerId,
    };
}
