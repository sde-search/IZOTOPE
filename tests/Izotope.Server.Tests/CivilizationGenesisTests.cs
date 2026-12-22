using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Civilization;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Genesis;
using Izotope.Naming;

namespace Izotope.Server.Tests;

public sealed class CivilizationGenesisTests
{
    private const int Seed = 42;
    private const int StarCount = 100;
    private const int PlanetsPerStar = 10;

    [Fact]
    public void Bind_creates_deterministic_space_and_planet_civilizations()
    {
        var config = new GenesisConfig { Seed = Seed };
        var entities = BuildWorld();
        var spaceStars = ExpectedSpaceStars(entities, config.Seed);
        var expectedPlanets = ExpectedPlanetHosts(entities, spaceStars, config.Seed);

        var result = GenesisCivilizations.Bind(config, entities);

        Assert.Equal(spaceStars.Count, result.SpaceCount);
        Assert.Equal(expectedPlanets.Count, result.PlanetCount);
        Assert.Equal(result.SpaceCount + result.PlanetCount, result.TotalCount);
        Assert.Equal(result.TotalCount, result.Entities.Count);
        Assert.Equal(result.TotalCount, result.Profiles.Count);
        Assert.Equal(entities.Count + result.TotalCount, result.All.Count);

        var maxInputId = entities.Max(entity => entity.Id);
        var createdIds = result.Entities.Select(entity => entity.Id).ToList();
        Assert.Equal(createdIds.Count, createdIds.Distinct().Count());
        Assert.All(createdIds, id => Assert.True(id > maxInputId));

        for (var i = 0; i < result.Entities.Count; i++)
        {
            var entity = result.Entities[i];
            var profile = result.Profiles[i];
            var host = entities.Single(item => item.Id == entity.ParentEntityId);

            Assert.Equal(EntityTemplates.Civilization, entity.TemplateName);
            Assert.Null(entity.ControllerPlayerId);
            Assert.Equal("{}", entity.SlotsJson);
            Assert.Null(entity.BlueprintId);
            Assert.Empty(entity.Properties);
            Assert.Equal(host.X, entity.X);
            Assert.Equal(host.Y, entity.Y);
            Assert.Equal(IdNameGenerator.Generate(entity.Id, NameKind.Player), entity.DisplayName);
            Assert.Equal(3, entity.DisplayName.Split(' ').Length);

            using var state = JsonDocument.Parse(entity.State);
            var civilization = state.RootElement.GetProperty(CivilizationStateJson.StateKey);
            var kind = civilization.GetProperty("kind").GetString();
            Assert.Equal(
                spaceStars.Contains(host.Id) ? CivilizationStateJson.KindSpace : CivilizationStateJson.KindPlanet,
                kind);
            Assert.Equal(
                entity.ParentEntityId!.Value.ToString(),
                civilization.GetProperty("hostEntityId").GetString());
            Assert.Equal("settlement", civilization.GetProperty("stage").GetString());
            Assert.Equal(string.Empty, civilization.GetProperty("biotype").GetString());
            Assert.Equal(0, civilization.GetProperty("createdTurn").GetInt64());
            Assert.Equal(0, civilization.GetProperty("lastTickTurn").GetInt64());

            Assert.Equal(entity.Id, profile.EntityId);
            Assert.Equal(entity.ParentEntityId, profile.HostEntityId);
            Assert.Equal(kind, profile.Kind);
            Assert.Equal(entity.DisplayName, profile.Name);
            Assert.Null(profile.PersonaText);
            Assert.Null(profile.PersonaJson);
            Assert.Equal(1, profile.PromptVersion);
            Assert.Equal(0, profile.CreatedTurn);
            Assert.Null(profile.OwnerPlayerId);
        }
    }

    [Fact]
    public void Space_civilization_owns_all_planets_of_its_system()
    {
        var config = new GenesisConfig { Seed = Seed };
        var entities = BuildWorld();
        var result = GenesisCivilizations.Bind(config, entities);
        var allById = result.All.ToDictionary(entity => entity.Id);

        var spaceCivs = result.Entities
            .Where(entity => StateKind(entity.State) == CivilizationStateJson.KindSpace)
            .ToList();
        Assert.NotEmpty(spaceCivs);
        var spaceStarIds = spaceCivs.Select(civ => civ.ParentEntityId!.Value).ToHashSet();
        var planetIdsInSpaceSystems = entities
            .Where(entity => MiningMath.IsPlanet(entity.TemplateName)
                && entity.ParentEntityId is { } starId
                && spaceStarIds.Contains(starId))
            .Select(entity => entity.Id)
            .ToHashSet();
        Assert.NotEmpty(planetIdsInSpaceSystems);

        foreach (var civ in spaceCivs)
        {
            var starId = civ.ParentEntityId!.Value;
            var planets = entities
                .Where(entity => MiningMath.IsPlanet(entity.TemplateName) && entity.ParentEntityId == starId)
                .ToList();
            foreach (var planet in planets)
            {
                var updated = allById[planet.Id];
                using var state = JsonDocument.Parse(updated.State);
                var owner = state.RootElement.GetProperty(CivilizationStateJson.OwnerKey);
                Assert.Equal(civ.Id.ToString(), owner.GetProperty("civilizationEntityId").GetString());
                Assert.Equal(CivilizationStateJson.KindSpace, owner.GetProperty("kind").GetString());
                Assert.DoesNotContain(result.Entities, created =>
                    created.ParentEntityId == planet.Id
                    && StateKind(created.State) == CivilizationStateJson.KindPlanet);
            }
        }

        var planetCivs = result.Entities
            .Where(entity => StateKind(entity.State) == CivilizationStateJson.KindPlanet)
            .ToList();
        Assert.NotEmpty(planetCivs);
        Assert.All(planetCivs, civ =>
        {
            var host = entities.Single(entity => entity.Id == civ.ParentEntityId);
            Assert.True(MiningMath.IsPlanet(host.TemplateName));
            Assert.DoesNotContain(host.ParentEntityId!.Value, spaceStarIds);
            Assert.DoesNotContain(host.Id, planetIdsInSpaceSystems);
        });
        Assert.Equal(planetCivs.Count, planetCivs.Select(civ => civ.ParentEntityId).Distinct().Count());
    }

    [Fact]
    public void Planet_state_preserves_existing_keys_and_records_when_marking_owner()
    {
        var config = new GenesisConfig { Seed = Seed };
        var entities = BuildWorld();
        var result = GenesisCivilizations.Bind(config, entities);

        var planets = entities.Where(entity => MiningMath.IsPlanet(entity.TemplateName)).ToList();
        foreach (var planet in planets)
        {
            var updated = result.All.Single(entity => entity.Id == planet.Id);
            using var state = JsonDocument.Parse(updated.State);
            Assert.Equal("yes", state.RootElement.GetProperty("keep").GetString());
            Assert.Equal(planet.TemplateName, updated.TemplateName);
            Assert.Equal(planet.DisplayName, updated.DisplayName);
            Assert.Equal(planet.X, updated.X);
            Assert.Equal(planet.Y, updated.Y);
            Assert.Equal(planet.ParentEntityId, updated.ParentEntityId);
            Assert.Equal(planet.SlotsJson, updated.SlotsJson);
            Assert.Equal(planet.Properties, updated.Properties);
            Assert.Equal(planet.State.Contains("keep"), updated.State.Contains("keep"));
        }
    }

    [Fact]
    public void Bind_is_deterministic_for_same_input()
    {
        var config = new GenesisConfig { Seed = Seed };
        var first = GenesisCivilizations.Bind(config, BuildWorld());
        var second = GenesisCivilizations.Bind(config, BuildWorld());

        Assert.Equal(first.SpaceCount, second.SpaceCount);
        Assert.Equal(first.PlanetCount, second.PlanetCount);
        Assert.Equal(first.Entities.Count, second.Entities.Count);

        for (var i = 0; i < first.Entities.Count; i++)
        {
            Assert.Equal(first.Entities[i].Id, second.Entities[i].Id);
            Assert.Equal(first.Entities[i].DisplayName, second.Entities[i].DisplayName);
            Assert.Equal(first.Entities[i].State, second.Entities[i].State);
            Assert.Equal(first.Entities[i].ParentEntityId, second.Entities[i].ParentEntityId);
            Assert.Equal(first.Profiles[i].EntityId, second.Profiles[i].EntityId);
            Assert.Equal(first.Profiles[i].Name, second.Profiles[i].Name);
            Assert.Equal(first.Profiles[i].Kind, second.Profiles[i].Kind);
            Assert.Equal(first.Profiles[i].HostEntityId, second.Profiles[i].HostEntityId);
        }

        var firstPlanets = first.All.Where(e => e.TemplateName != EntityTemplates.Civilization).ToList();
        var secondPlanets = second.All.Where(e => e.TemplateName != EntityTemplates.Civilization).ToList();
        Assert.Equal(firstPlanets.Count, secondPlanets.Count);
        for (var i = 0; i < firstPlanets.Count; i++)
            Assert.Equal(firstPlanets[i].State, secondPlanets[i].State);
    }

    [Fact]
    public void Empty_world_produces_no_civilizations()
    {
        var result = GenesisCivilizations.Bind(new GenesisConfig { Seed = Seed }, []);

        Assert.Equal(0, result.SpaceCount);
        Assert.Equal(0, result.PlanetCount);
        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.All);
        Assert.Empty(result.Entities);
        Assert.Empty(result.Profiles);
    }

    [Fact]
    public void Legacy_planet_without_parent_uses_nearest_star_for_ownership()
    {
        var config = new GenesisConfig
        {
            Seed = FindSeedWithOnlyFirstStarCivilized(),
        };
        var entities = new List<WorldEntityRecord>
        {
            new() { Id = 1, TemplateName = EntityTemplates.Star, DisplayName = "S1", X = 0, Y = 0 },
            new() { Id = 2, TemplateName = EntityTemplates.Star, DisplayName = "S2", X = 1_000_000, Y = 0 },
            new()
            {
                Id = 100, TemplateName = EntityTemplates.Planet, DisplayName = "P100",
                X = 50, Y = 0, ParentEntityId = null, State = """{"keep":"yes"}""",
            },
            new()
            {
                Id = 200, TemplateName = EntityTemplates.Planet, DisplayName = "P200",
                X = 999_950, Y = 0, ParentEntityId = null, State = """{"keep":"yes"}""",
            },
        };

        var result = GenesisCivilizations.Bind(config, entities);
        var spaceCiv = Assert.Single(result.Entities,
            entity => StateKind(entity.State) == CivilizationStateJson.KindSpace);
        Assert.Equal(1, spaceCiv.ParentEntityId);

        var nearFirst = result.All.Single(entity => entity.Id == 100);
        using var state = JsonDocument.Parse(nearFirst.State);
        var owner = state.RootElement.GetProperty(CivilizationStateJson.OwnerKey);
        Assert.Equal(spaceCiv.Id.ToString(), owner.GetProperty("civilizationEntityId").GetString());
        Assert.Equal("yes", state.RootElement.GetProperty("keep").GetString());

        var nearSecond = result.All.Single(entity => entity.Id == 200);
        using var farState = JsonDocument.Parse(nearSecond.State);
        Assert.False(farState.RootElement.TryGetProperty(CivilizationStateJson.OwnerKey, out _));
        Assert.Equal("yes", farState.RootElement.GetProperty("keep").GetString());
    }

    [Fact]
    public void Civilization_template_capabilities_icon_and_mining_protection()
    {
        Assert.Equal(EntityTemplates.MapKindCivilization, EntityTemplates.GetMapKind(EntityTemplates.Civilization));
        Assert.Equal(EntityTemplates.Civilization, EntityTemplates.FromMapKind(EntityTemplates.MapKindCivilization));
        Assert.True(EntityTemplates.HasCapability(EntityTemplates.Civilization, EntityCapabilities.IsVisibleOnMap));
        Assert.False(EntityTemplates.HasCapability(EntityTemplates.Civilization, EntityCapabilities.IsExtractable));
        Assert.False(EntityTemplates.HasCapability(EntityTemplates.Civilization, EntityCapabilities.CanMove));
        Assert.False(EntityTemplates.HasCapability(EntityTemplates.Civilization, EntityCapabilities.HasAntenna));
        Assert.False(EntityTemplates.HasCapability(EntityTemplates.Civilization, EntityCapabilities.CanReceiveChat));

        var descriptor = EntityIconRecipe.Describe(EntityTemplates.MapKindCivilization, 2000);
        Assert.Equal("station", descriptor.ShapeKind);
        Assert.False(descriptor.HasRings);
        Assert.NotEmpty(EntityIconRecipe.Render(EntityTemplates.MapKindCivilization, 2000).Data);

        Assert.False(MiningMath.TargetKindAllowed("any", EntityTemplates.Civilization));
        Assert.False(MiningMath.IsAllowedTarget("any", EntityTemplates.Civilization, null, null));
        Assert.False(MiningMath.IsAllowedTarget("any", EntityTemplates.Civilization, 1001, 1001));
        Assert.False(MiningMath.IsAllowedTarget("star", EntityTemplates.Civilization, null, null));
    }

    [Fact]
    public void System_without_any_civilization_is_allowed()
    {
        var entities = new List<WorldEntityRecord>
        {
            new()
            {
                Id = 1, TemplateName = EntityTemplates.Star, DisplayName = "S1",
                X = 0, Y = 0, State = "{}",
            },
            new()
            {
                Id = 100, TemplateName = EntityTemplates.Planet, DisplayName = "P100",
                X = 1_000, Y = 0, ParentEntityId = 1, State = """{"keep":"yes"}""",
            },
            new()
            {
                Id = 101, TemplateName = EntityTemplates.RockyPlanet, DisplayName = "P101",
                X = 2_000, Y = 0, ParentEntityId = 1, State = """{"keep":"yes"}""",
            },
        };
        var seed = FindSeedWithoutCivilizations(1, [100, 101]);

        var result = GenesisCivilizations.Bind(new GenesisConfig { Seed = seed }, entities);

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Entities);
        Assert.Empty(result.Profiles);
        Assert.Equal(entities.Count, result.All.Count);
        foreach (var planet in entities.Where(entity => MiningMath.IsPlanet(entity.TemplateName)))
        {
            var updated = result.All.Single(entity => entity.Id == planet.Id);
            using var state = JsonDocument.Parse(updated.State);
            Assert.False(state.RootElement.TryGetProperty(CivilizationStateJson.OwnerKey, out _));
            Assert.Equal("yes", state.RootElement.GetProperty("keep").GetString());
        }
    }

    [Fact]
    public void State_mark_owner_handles_broken_or_empty_state()
    {
        var fromEmpty = CivilizationStateJson.MarkOwner(null, CivilizationStateJson.KindSpace, 77);
        using var emptyDoc = JsonDocument.Parse(fromEmpty);
        var owner = emptyDoc.RootElement.GetProperty(CivilizationStateJson.OwnerKey);
        Assert.Equal("77", owner.GetProperty("civilizationEntityId").GetString());
        Assert.Equal("space", owner.GetProperty("kind").GetString());

        var fromBroken = CivilizationStateJson.MarkOwner("not-json", CivilizationStateJson.KindSpace, 78);
        using var brokenDoc = JsonDocument.Parse(fromBroken);
        Assert.Equal("78", brokenDoc.RootElement
            .GetProperty(CivilizationStateJson.OwnerKey)
            .GetProperty("civilizationEntityId").GetString());

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CivilizationStateJson.Create("other", 1));
    }

    private static string? StateKind(string stateJson)
    {
        using var doc = JsonDocument.Parse(stateJson);
        return doc.RootElement
            .GetProperty(CivilizationStateJson.StateKey)
            .GetProperty("kind")
            .GetString();
    }

    private static int FindSeedWithOnlyFirstStarCivilized()
    {
        for (var seed = 0; seed < 10_000; seed++)
        {
            if (CivilizationPlacement.IsSpaceCivilization(seed, new EntityId(1))
                && !CivilizationPlacement.IsSpaceCivilization(seed, new EntityId(2)))
                return seed;
        }
        throw new InvalidOperationException("No suitable seed found");
    }

    private static int FindSeedWithoutCivilizations(long starId, long[] planetIds)
    {
        for (var seed = 0; seed < 100_000; seed++)
        {
            if (CivilizationPlacement.IsSpaceCivilization(seed, new EntityId((ulong)starId)))
                continue;
            if (planetIds.Any(id =>
                    CivilizationPlacement.HasPlanetCivilization(seed, new EntityId((ulong)id))))
                continue;
            return seed;
        }
        throw new InvalidOperationException("No seed without civilizations found");
    }

    private static HashSet<long> ExpectedSpaceStars(List<WorldEntityRecord> entities, int seed) =>
        entities
            .Where(entity => entity.TemplateName == EntityTemplates.Star)
            .Where(entity => CivilizationPlacement.IsSpaceCivilization(seed, new EntityId((ulong)entity.Id)))
            .Select(entity => entity.Id)
            .ToHashSet();

    private static HashSet<long> ExpectedPlanetHosts(
        List<WorldEntityRecord> entities,
        HashSet<long> spaceStars,
        int seed) =>
        entities
            .Where(entity => MiningMath.IsPlanet(entity.TemplateName))
            .Where(entity => entity.ParentEntityId is not { } starId || !spaceStars.Contains(starId))
            .Where(entity => CivilizationPlacement.HasPlanetCivilization(seed, new EntityId((ulong)entity.Id)))
            .Select(entity => entity.Id)
            .ToHashSet();

    private static List<WorldEntityRecord> BuildWorld()
    {
        var list = new List<WorldEntityRecord>();
        for (var i = 0; i < StarCount; i++)
        {
            var id = i + 1L;
            list.Add(new WorldEntityRecord
            {
                Id = id,
                TemplateName = EntityTemplates.Star,
                DisplayName = $"S{id}",
                X = i * 100_000L,
                Y = (i % 7) * 50_000L,
                State = "{}",
            });
        }

        for (var i = 0; i < StarCount; i++)
        {
            var starId = i + 1L;
            for (var j = 0; j < PlanetsPerStar; j++)
            {
                var planetId = 1000L + i * PlanetsPerStar + j;
                var template = (j % 3) switch
                {
                    0 => EntityTemplates.Planet,
                    1 => EntityTemplates.RockyPlanet,
                    _ => EntityTemplates.GasPlanet,
                };
                list.Add(new WorldEntityRecord
                {
                    Id = planetId,
                    TemplateName = template,
                    DisplayName = $"P{planetId}",
                    X = i * 100_000L + (j + 1) * 500L,
                    Y = (i % 7) * 50_000L + (j + 1) * 300L,
                    ParentEntityId = starId,
                    State = """{"keep":"yes"}""",
                    BlueprintId = "bp_test",
                });
            }
        }

        return list;
    }
}
