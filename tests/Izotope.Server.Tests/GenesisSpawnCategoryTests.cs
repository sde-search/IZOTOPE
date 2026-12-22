using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Genesis;

namespace Izotope.Server.Tests;

public sealed class GenesisSpawnCategoryTests
{
    [Fact]
    public void Category_star_wildcard_uses_all_star_blueprints()
    {
        var stars = Enumerable.Range(1, 8)
            .Select(index => Entry($"bp_lab_star_{index}", "Star", 101))
            .ToList();
        var catalog = new LabBlueprintCatalog
        {
            Star = stars[0],
            Stars = stars,
            ById = stars.ToDictionary(entry => entry.BlueprintId, entry => entry, StringComparer.Ordinal),
        };
        var config = Config(
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "category:Star",
                Count = 32,
                Mass = "1000",
                Placement = "star",
            });

        var result = GenesisSpawner.Spawn(config, catalog);

        var starBodies = result.Bodies.Where(body => body.TemplateName == EntityTemplates.Star).ToList();
        Assert.Equal(32, starBodies.Count);
        Assert.Equal(8, starBodies.Select(body => body.BlueprintId).Distinct().Count());
    }

    [Fact]
    public void Category_planet_wildcard_prefers_t3_over_t2_and_t1()
    {
        var t1 = Entry("bp_lab_planet_t1", "Planet", 102);
        var t2 = Entry("bp_lab_planet_t2", "Planet", 202);
        var t3 = Entry("bp_lab_planet_t3", "Planet", 302);
        var planets = new[] { t1, t2, t3 };
        var star = Entry("bp_lab_star_1", "Star", 101);
        var catalog = new LabBlueprintCatalog
        {
            Star = star,
            Planet = t1,
            Stars = [star],
            Planets = planets,
            ById = planets.Append(star).ToDictionary(entry => entry.BlueprintId, entry => entry, StringComparer.Ordinal),
        };
        var config = Config(
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "category:Star",
                Count = 1,
                Mass = "1000",
                Placement = "star",
            },
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "category:Planet",
                Count = 600,
                Mass = "100",
                Placement = "planet",
            });
        config = new GenesisConfig
        {
            Seed = config.Seed,
            StarterShipProtium = config.StarterShipProtium,
            SpiralGalaxy = config.SpiralGalaxy,
            PlayerShip = config.PlayerShip,
            Spawn = config.Spawn,
            PlanetGeneration = new GenesisConfig.PlanetGenerationConfig
            {
                MinOrbitRadius = 100,
                MaxOrbitRadius = 10_000,
                MinDistanceBetweenPlanets = 10,
                MaxPlanetsPerStar = 11,
            },
        };

        var result = GenesisSpawner.Spawn(config, catalog);

        var counts = result.Bodies
            .Where(body => body.TemplateName == EntityTemplates.Planet)
            .GroupBy(body => body.BlueprintId ?? "")
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        Assert.Equal(3, counts.Count);
        Assert.True(counts["bp_lab_planet_t3"] > counts["bp_lab_planet_t2"], string.Join(",", counts));
        Assert.True(counts["bp_lab_planet_t2"] > counts["bp_lab_planet_t1"], string.Join(",", counts));
    }

    [Fact]
    public void Category_wildcard_without_entries_throws()
    {
        var catalog = new LabBlueprintCatalog();
        var config = Config(new GenesisConfig.SpawnConfig
        {
            BlueprintId = "category:Star",
            Count = 1,
            Mass = "1000",
            Placement = "star",
        });

        var ex = Assert.Throws<InvalidOperationException>(() => GenesisSpawner.Spawn(config, catalog));
        Assert.Contains("категории", ex.Message, StringComparison.Ordinal);
    }

    private static LabBlueprintEntry Entry(string id, string category, uint ledgerId) => new()
    {
        BlueprintId = id,
        Category = category,
        Graph = new BlueprintGraph
        {
            Name = id,
            Nodes = [new BlueprintGraphNode { Id = 1, Label = "Ядро", LedgerId = ledgerId, Mass = 1 }],
        },
    };

    private static GenesisConfig Config(params GenesisConfig.SpawnConfig[] spawn) => new()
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
        PlayerShip = new GenesisConfig.PlayerShipConfig { Mass = "100" },
        Spawn = spawn.ToList(),
    };
}
