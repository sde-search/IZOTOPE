using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Genesis;

namespace Izotope.Core.Tests;

public sealed class GenesisWorldGeneratorTests
{
    [Fact]
    public async Task Loads_config_and_generates_world_in_memory()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);

        var config = GenesisConfig.Load(configPath);
        Assert.NotNull(config);
        Assert.Equal(42, config.Seed);

        // Проверяем бюджеты прекурсоров
        Assert.True(config.PrecursorBudgets.Count >= 8);
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var budget = config.GetPrecursorBudget(prec);
            Assert.True(budget > UInt128.Zero, $"Precursor {prec} has no budget");
        }

        // Проверяем массы сущностей
        Assert.True(config.GetEntityMass("Star") > UInt128.Zero);
        Assert.True(config.GetEntityMass("RockyPlanet") > UInt128.Zero);
        Assert.True(config.GetEntityMass("GasPlanet") > UInt128.Zero);
        Assert.True(config.GetEntityMass("PlayerShip") > UInt128.Zero);
    }

    [Fact]
    public async Task WorldGenerator_produces_entities_without_database()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);
        var config = GenesisConfig.Load(configPath);

        var generator = new WorldGenerator(config, labCatalog: CatalogWithPlayerRole());
        var result = await generator.GenerateAsync();

        Assert.True(result.TotalStars > 0, "Expected at least one star");
        Assert.True(result.HasPlayerShip, "Expected a player ship");
        Assert.InRange(result.PlayerShipX, config.World.MinX, config.World.MaxX);
        Assert.InRange(result.PlayerShipY, config.World.MinY, config.World.MaxY);
        Assert.True(result.TotalCivilizations > 0, "Expected at least one civilization");
        Assert.Equal(result.TotalCivilizations, result.SpaceCivilizations + result.PlanetCivilizations);
    }

    [Fact]
    public async Task WorldGenerator_deterministic_same_seed()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);
        var config = GenesisConfig.Load(configPath);

        var gen1 = new WorldGenerator(config, labCatalog: CatalogWithPlayerRole());
        var gen2 = new WorldGenerator(config, labCatalog: CatalogWithPlayerRole());
        var result1 = await gen1.GenerateAsync();
        var result2 = await gen2.GenerateAsync();

        Assert.Equal(result1.TotalStars, result2.TotalStars);
        Assert.Equal(result1.TotalPlanets, result2.TotalPlanets);
        Assert.Equal(result1.TotalCivilizations, result2.TotalCivilizations);
        Assert.Equal(result1.SpaceCivilizations, result2.SpaceCivilizations);
        Assert.Equal(result1.PlanetCivilizations, result2.PlanetCivilizations);
    }

    private static LabBlueprintCatalog CatalogWithPlayerRole(string role = "player_start")
    {
        var catalog = LabBlueprintCatalog.Load();
        var byId = catalog.ById.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        const string shipId = "bp_lab_n_193784f4";
        if (byId.TryGetValue(shipId, out var ship))
        {
            var roles = ship.Graph.Roles.Contains(role, StringComparer.Ordinal)
                ? ship.Graph.Roles
                : ship.Graph.Roles.Append(role).ToList();
            byId[shipId] = new LabBlueprintEntry
            {
                BlueprintId = ship.BlueprintId,
                Category = ship.Category,
                Graph = new BlueprintGraph
                {
                    Name = ship.Graph.Name,
                    Nodes = ship.Graph.Nodes,
                    Properties = ship.Graph.Properties,
                    Roles = roles,
                },
            };
        }

        return new LabBlueprintCatalog
        {
            Star = catalog.Star,
            Planet = catalog.Planet,
            ById = byId,
        };
    }

    private static string? FindConfigPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var c = Path.Combine(dir.FullName, "src", "Izotope.Genesis", "Data", "genesis_config.json");
            if (File.Exists(c)) return c;
            dir = dir.Parent;
        }
        return null;
    }
}