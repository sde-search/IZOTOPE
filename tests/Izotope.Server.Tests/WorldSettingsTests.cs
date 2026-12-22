using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;

namespace Izotope.Server.Tests;

public sealed class WorldSettingsTests
{
    [Fact]
    public void Default_world_settings_are_valid_and_version_has_git_format()
    {
        var defaults = WorldSettings.Default;
        Assert.Empty(defaults.Validate());
        Assert.Equal(40, defaults.Stars);
        Assert.Equal(300, defaults.Planets);
        Assert.Matches(@"^0\.0\.\d+$", AppVersion.Number);
        Assert.NotEqual("1", AppVersion.Number);
    }

    [Fact]
    public void Invalid_world_settings_are_rejected_with_clear_errors()
    {
        var invalid = new WorldSettings
        {
            Stars = 0,
            Planets = -1,
            Seed = -5,
            StarMass = "0",
            PlanetMass = "abc",
            StarterProtium = "-1",
        };

        var errors = invalid.Validate();
        Assert.Contains(errors, e => e.Contains("Звёзд"));
        Assert.Contains(errors, e => e.Contains("Планет"));
        Assert.Contains(errors, e => e.Contains("Seed"));
        Assert.Contains(errors, e => e.Contains("Масса звезды"));
        Assert.Contains(errors, e => e.Contains("Масса планеты"));
        Assert.Contains(errors, e => e.Contains("Стартовый протий"));
        var tooBig = new WorldSettings { StarMass = "1000000000000000000000000000001" }.Validate();
        Assert.Contains(tooBig, e => e.Contains("Масса звезды"));

        var boundaries = new WorldSettings
        {
            Stars = WorldSettings.MaxStars,
            Planets = WorldSettings.MaxPlanets,
            Seed = 0,
            StarMass = "1",
            PlanetMass = "1",
            StarterProtium = "0",
        };
        Assert.Empty(boundaries.Validate());
    }

    [Fact]
    public void Genesis_config_applies_world_settings_to_spawn_and_seed()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);
        var config = GenesisConfig.Load(configPath);

        var settings = new WorldSettings
        {
            Stars = 5,
            Planets = 7,
            Seed = 99,
            StarMass = "123000",
            PlanetMass = "456000",
            StarterProtium = "25",
        };
        var applied = config.WithWorldSettings(settings);

        Assert.Equal(99, applied.Seed);
        Assert.Equal("25", applied.StarterShipProtium);
        Assert.Equal("123000", applied.EntityMasses["Star"]);
        Assert.Equal("456000", applied.EntityMasses["Planet"]);

        var starSpawns = applied.Spawn.Where(s => s.Placement == "star").ToList();
        var planetSpawns = applied.Spawn.Where(s => s.Placement == "planet").ToList();
        Assert.Equal(5, starSpawns.Sum(s => s.Count));
        Assert.All(starSpawns, s => Assert.Equal("123000", s.Mass));
        Assert.Equal(7, planetSpawns.Sum(s => s.Count));
        Assert.All(planetSpawns, s => Assert.Equal("456000", s.Mass));

        // Исходная конфигурация не мутирована
        Assert.Equal(42, config.Seed);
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
