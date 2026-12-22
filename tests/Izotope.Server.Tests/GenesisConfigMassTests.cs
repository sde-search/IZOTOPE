using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Genesis;

namespace Izotope.Server.Tests;

public sealed class GenesisConfigMassTests
{
    [Fact]
    public void Loaded_config_derives_entity_masses_from_spawn_and_player_ship()
    {
        var path = FindConfigPath();
        var config = GenesisConfig.Load(path);

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.False(doc.RootElement.TryGetProperty("entityMasses", out _),
            "genesis_config.json не должен дублировать entityMasses — источник истины spawn[].mass/playerShip.mass");

        var starMass = doc.RootElement.GetProperty("spawn").EnumerateArray()
            .Single(x => x.GetProperty("placement").GetString() == "star")
            .GetProperty("mass").GetString()!;
        var planetMass = doc.RootElement.GetProperty("spawn").EnumerateArray()
            .Single(x => x.GetProperty("placement").GetString() == "planet")
            .GetProperty("mass").GetString()!;
        var shipMass = doc.RootElement.GetProperty("playerShip").GetProperty("mass").GetString()!;

        Assert.Equal(starMass, config.EntityMasses[EntityTemplates.Star]);
        Assert.Equal(planetMass, config.EntityMasses[EntityTemplates.Planet]);
        Assert.Equal(planetMass, config.EntityMasses[EntityTemplates.RockyPlanet]);
        Assert.Equal(planetMass, config.EntityMasses[EntityTemplates.GasPlanet]);
        Assert.Equal(shipMass, config.EntityMasses[EntityTemplates.PlayerShip]);
        Assert.Equal(UInt128.Parse(planetMass), config.GetEntityMass("Planet"));
        Assert.Equal(UInt128.Parse(shipMass), config.GetEntityMass("PlayerShip"));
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

    [Fact]
    public void Load_preserves_legacy_gas_mass_and_fills_missing_planet_aliases()
    {
        var path = TempPath();
        try
        {
            File.WriteAllText(path, ConfigJson(starMass: "100", planetMass: "200", shipMass: "300",
                legacyEntityMasses: "{\"Star\":\"100\",\"GasPlanet\":\"350\",\"PlayerShip\":\"300\"}"));

            var config = GenesisConfig.Load(path);

            Assert.Equal("100", config.EntityMasses[EntityTemplates.Star]);
            Assert.Equal("200", config.EntityMasses[EntityTemplates.Planet]);
            Assert.Equal("200", config.EntityMasses[EntityTemplates.RockyPlanet]);
            Assert.Equal("350", config.EntityMasses[EntityTemplates.GasPlanet]);
            Assert.Equal("300", config.EntityMasses[EntityTemplates.PlayerShip]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Load_accepts_multiple_planet_spawns_with_different_masses()
    {
        var path = TempPath();
        try
        {
            File.WriteAllText(path, """
            {
              "seed": 1,
              "playerShip": { "mass": "300" },
              "spawn": [
                { "blueprintId": "star", "count": 1, "mass": "100", "placement": "star" },
                { "blueprintId": "planet-a", "count": 1, "mass": "200", "placement": "planet" },
                { "blueprintId": "planet-b", "count": 1, "mass": "400", "placement": "planet" }
              ]
            }
            """);

            var config = GenesisConfig.Load(path);

            Assert.Equal(2, config.Spawn.Count(x => x.Placement == "planet"));
            Assert.Equal("200", config.Spawn.First(x => x.BlueprintId == "planet-a").Mass);
            Assert.Equal("400", config.Spawn.First(x => x.BlueprintId == "planet-b").Mass);
            Assert.Equal("100", config.EntityMasses[EntityTemplates.Star]);
            Assert.False(config.EntityMasses.ContainsKey(EntityTemplates.Planet));
            Assert.Equal("300", config.EntityMasses[EntityTemplates.PlayerShip]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Player_ship_cargo_has_extra_protium_for_ten_interstellar_scans()
    {
        var config = GenesisConfig.Load(FindConfigPath());
        var cargo = config.GetPlayerShipCargo();
        var protium = cargo[SubstanceLedgers.Protium];

        // 50 000 — полный бак; +2 000 = 10 межзвёздных импульсов по 200 (100 × множитель 2).
        Assert.Equal(new UInt128(0, 52_000), protium);
        Assert.Equal(new UInt128(0, 2_000), protium - new UInt128(0, 50_000));
        Assert.Equal(new UInt128(0, 200), FuelMath.PulseCost(FuelSettings.Default) * 2);
    }

    [Fact]
    public void Load_rejects_zero_player_ship_mass()
    {
        var path = TempPath();
        try
        {
            File.WriteAllText(path, ConfigJson(starMass: "100", planetMass: "200", shipMass: "0", legacyEntityMasses: null));
            var ex = Assert.Throws<InvalidOperationException>(() => GenesisConfig.Load(path));
            Assert.Contains("playerShip.mass", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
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
