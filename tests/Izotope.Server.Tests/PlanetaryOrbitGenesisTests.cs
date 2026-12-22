using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Genesis;

namespace Izotope.Server.Tests;

public sealed class PlanetaryOrbitGenesisTests
{
    [Fact]
    public void Spawned_planets_get_deterministic_non_crossing_orbits_around_their_star()
    {
        var config = Config();
        var catalog = Catalog();

        var first = GenesisSpawner.Spawn(config, catalog);
        var second = GenesisSpawner.Spawn(config, catalog);

        var stars = first.Bodies.Where(body => body.TemplateName == EntityTemplates.Star).ToList();
        var planets = first.Bodies.Where(body => body.TemplateName == EntityTemplates.Planet).ToList();
        Assert.Equal(2, stars.Count);
        Assert.Equal(5, planets.Count);

        var byStar = new Dictionary<long, List<(OrbitSpec Orbit, WorldEntityRecord Planet)>>();
        foreach (var planet in planets)
        {
            Assert.True(OrbitStateJson.TryRead(planet.State, out var orbit));
            Assert.NotNull(orbit);
            Assert.Equal(planet.ParentEntityId, orbit!.StarId);
            Assert.InRange(orbit.PhasePermille, 0, 999);
            Assert.InRange(orbit.PeriodTurns, 720, 2160);

            var star = stars.Single(item => item.Id == orbit.StarId);
            var (x, y) = OrbitMath.Position(star.X, star.Y, orbit, 0);
            Assert.Equal(x, planet.X);
            Assert.Equal(y, planet.Y);

            if (!byStar.TryGetValue(orbit.StarId, out var list))
            {
                list = [];
                byStar[orbit.StarId] = list;
            }
            list.Add((orbit, planet));
        }

        foreach (var (_, list) in byStar)
        {
            var radii = list.Select(item => item.Orbit.Radius).OrderBy(r => r).ToList();
            Assert.Equal(radii.Count, radii.Distinct().Count());
            for (var i = 1; i < radii.Count; i++)
                Assert.True(radii[i] - radii[i - 1] >= config.PlanetGeneration.MinDistanceBetweenPlanets);
            Assert.All(radii, radius =>
                Assert.InRange(radius, config.PlanetGeneration.MinOrbitRadius, config.PlanetGeneration.MaxOrbitRadius));
        }

        // Тот же seed и конфигурация — те же координаты и орбиты.
        var firstById = first.Bodies.ToDictionary(body => body.Id);
        foreach (var body in second.Bodies)
        {
            var same = firstById[body.Id];
            Assert.Equal(same.X, body.X);
            Assert.Equal(same.Y, body.Y);
            Assert.Equal(same.State, body.State);
        }
    }

    private static GenesisConfig Config() => new()
    {
        Seed = 42,
        StarterShipProtium = "0",
        SpiralGalaxy = new GenesisConfig.SpiralGalaxyConfig
        {
            Radius = 500_000,
            CoreRadius = 100_000,
            CoreStars = 20,
            ArmStars = 20,
            BridgeStars = 5,
        },
        PlanetGeneration = new GenesisConfig.PlanetGenerationConfig
        {
            MinOrbitRadius = 1_000,
            MaxOrbitRadius = 5_000,
            MinDistanceBetweenPlanets = 300,
            OrbitPeriodTurnsMin = 720,
            OrbitPeriodTurnsMax = 2_160,
        },
        Spawn =
        [
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "bp_star",
                Count = 2,
                Mass = "800",
                Placement = "star",
            },
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "bp_planet",
                Count = 5,
                Mass = "2000",
                Placement = "planet",
            },
        ],
    };

    private static LabBlueprintCatalog Catalog()
    {
        var star = new LabBlueprintEntry
        {
            BlueprintId = "bp_star",
            Category = "Star",
            Graph = new BlueprintGraph
            {
                Name = "Звезда",
                Nodes = [new() { Id = 1, Label = "Ядро", LedgerId = 2, Mass = 1 }],
            },
        };
        var planet = new LabBlueprintEntry
        {
            BlueprintId = "bp_planet",
            Category = "Planet",
            Graph = new BlueprintGraph
            {
                Name = "Планета",
                Nodes = [new() { Id = 1, Label = "Ядро", LedgerId = 2, Mass = 1 }],
            },
        };
        return new LabBlueprintCatalog
        {
            Star = star,
            Planet = planet,
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [star.BlueprintId] = star,
                [planet.BlueprintId] = planet,
            },
        };
    }
}
