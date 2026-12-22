using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;

namespace Izotope.Core.Tests;

public sealed class GenesisConfigMassTests
{
    [Fact]
    public void Loaded_config_derives_entity_masses_from_spawn_and_player_ship()
    {
        var path = FindConfigPath();
        var config = GenesisConfig.Load(path);

        Assert.Equal("2000000000000000000", config.EntityMasses[EntityTemplates.Star]);
        Assert.Equal("170000000000000000", config.EntityMasses[EntityTemplates.Planet]);
        Assert.Equal("170000000000000000", config.EntityMasses[EntityTemplates.RockyPlanet]);
        Assert.Equal("170000000000000000", config.EntityMasses[EntityTemplates.GasPlanet]);
        Assert.Equal("5000000", config.EntityMasses[EntityTemplates.PlayerShip]);
        Assert.Equal(UInt128.Parse("170000000000000000"), config.GetEntityMass("Planet"));
        Assert.Equal(UInt128.Parse("5000000"), config.GetEntityMass("PlayerShip"));

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.False(doc.RootElement.TryGetProperty("entityMasses", out _),
            "genesis_config.json не должен дублировать entityMasses — источник истины spawn[].mass/playerShip.mass");
    }

    [Fact]
    public void Load_rejects_mismatched_legacy_entity_masses_block()
    {
        var path = TempPath();
        try
        {
            File.WriteAllText(path, ConfigJson(starMass: "100", planetMass: "200", shipMass: "300",
                legacyEntityMasses: "{\"Star\":\"999\"}"));

            var ex = Assert.Throws<InvalidOperationException>(() => GenesisConfig.Load(path));
            Assert.Contains("расходится", ex.Message, StringComparison.Ordinal);
            Assert.Contains("Star", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Load_rejects_missing_or_zero_spawn_mass()
    {
        var path = TempPath();
        try
        {
            File.WriteAllText(path, ConfigJson(starMass: "", planetMass: "200", shipMass: "300", legacyEntityMasses: null));

            var ex = Assert.Throws<InvalidOperationException>(() => GenesisConfig.Load(path));
            Assert.Contains("масса", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void WithWorldSettings_updates_all_derived_mass_keys_and_spawn_consistently()
    {
        var config = GenesisConfig.Load(FindConfigPath());
        var applied = config.WithWorldSettings(new WorldSettings
        {
            Stars = 5,
            Planets = 7,
            Seed = 99,
            StarMass = "123000",
            PlanetMass = "456000",
            StarterProtium = "25",
        });

        Assert.Equal("123000", applied.EntityMasses[EntityTemplates.Star]);
        Assert.Equal("456000", applied.EntityMasses[EntityTemplates.Planet]);
        Assert.Equal("456000", applied.EntityMasses[EntityTemplates.RockyPlanet]);
        Assert.Equal("456000", applied.EntityMasses[EntityTemplates.GasPlanet]);
        Assert.Equal("5000000", applied.EntityMasses[EntityTemplates.PlayerShip]);
        Assert.Equal(UInt128.Parse("123000"), applied.GetEntityMass(EntityTemplates.Star));
        Assert.Equal(UInt128.Parse("456000"), applied.GetEntityMass(EntityTemplates.GasPlanet));
        Assert.All(applied.Spawn.Where(s => s.Placement == "star"), s => Assert.Equal("123000", s.Mass));
        Assert.All(applied.Spawn.Where(s => s.Placement == "planet"), s => Assert.Equal("456000", s.Mass));
    }

    private static string ConfigJson(
        string starMass,
        string planetMass,
        string shipMass,
        string? legacyEntityMasses)
    {
        var massesBlock = legacyEntityMasses == null ? "" : $",\"entityMasses\":{legacyEntityMasses}";
        return $$"""
        {
          "seed": 1,
          "playerShip": { "mass": "{{shipMass}}" },
          "spawn": [
            { "blueprintId": "star", "count": 1, "mass": "{{starMass}}", "placement": "star" },
            { "blueprintId": "planet", "count": 1, "mass": "{{planetMass}}", "placement": "planet" }
          ]{{massesBlock}}
        }
        """;
    }

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-masses-" + Guid.NewGuid().ToString("N") + ".json");

    private static string FindConfigPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var path = Path.Combine(dir.FullName, "src", "Izotope.Genesis", "Data", "genesis_config.json");
            if (File.Exists(path)) return path;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("genesis_config.json not found");
    }
}
