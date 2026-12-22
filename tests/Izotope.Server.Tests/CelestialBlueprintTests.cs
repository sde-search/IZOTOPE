using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

using Izotope.Core.Storage;

namespace Izotope.Server.Tests;

public sealed class CelestialBlueprintTests
{
    [Fact]
    public void Star_and_planet_blueprints_are_valid_across_all_galaxy_regions_and_conserve_mass()
    {
        var hotspots = new List<RareHotspot>
        {
            new(0, 0, 500_000, Kind: 0),
            new(1_000_000, 0, 500_000, Kind: 1),
        };
        var profile = new RegionalCompositionProfile(seed: 42, galaxyRadius: 5_000_000, provinceScale: 450_000, hotspots);

        (long X, long Y)[] coords =
        [
            (0, 0),
            (1_000_000, 0),
            (2_500_000, -1_500_000),
            (4_800_000, 0),
        ];

        string[] templates = [EntityTemplates.Star, EntityTemplates.RockyPlanet, EntityTemplates.GasPlanet];
        UInt128 mass = new(0, 1_000_000_000_000);

        foreach (var tpl in templates)
        {
            foreach (var (x, y) in coords)
            {
                var shares = profile.GetComposition(tpl, x, y);
                var (parts, _) = IntegerShareDistributor.Distribute(mass, shares);
                var dict = new Dictionary<LedgerId, UInt128>();
                foreach (var (sub, amt) in parts)
                    if (amt > UInt128.Zero) dict[sub] = amt;

                var node = CelestialBlueprintFactory.CreateForTemplate(tpl, dict);
                Assert.NotNull(node);

                var expectedBp = tpl == EntityTemplates.Star
                    ? CelestialBlueprintCatalog.StarBasicId
                    : CelestialBlueprintCatalog.PlanetBasicId;
                Assert.Equal(expectedBp, node!.BlueprintId);

                var validation = BlueprintValidator.Validate(node, BlueprintRegistry.Default);
                Assert.True(validation.IsValid, $"{tpl} at ({x},{y}): {string.Join("; ", validation.Errors)}");

                var flat = BlueprintValidator.FlattenTotalMaterials(node);
                Assert.Equal(dict.Count, flat.Count);
                foreach (var (sub, expectedMass) in dict)
                    Assert.Equal(expectedMass, flat[sub]);
            }
        }
    }

    [Fact]
    public void BlueprintSerializer_round_trips_and_encodes_uint128_mass_as_strings()
    {
        Assert.Null(BlueprintSerializer.Deserialize(null));
        Assert.Null(BlueprintSerializer.Deserialize("{}"));

        var starMasses = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.SolarCore] = UInt128.Parse("1200000000000000000"),
            [SubstanceLedgers.CoronaPlasma] = UInt128.Parse("600000000000000000"),
            [SubstanceLedgers.DwarfAsh] = UInt128.Parse("150000000000000000"),
            [SubstanceLedgers.MagnetarCrust] = UInt128.Parse("50000000000000000"),
        };

        var original = CelestialBlueprintFactory.CreateStar(starMasses);
        var json = BlueprintSerializer.Serialize(original);

        using (var doc = JsonDocument.Parse(json))
        {
            var fusionMass = doc.RootElement
                .GetProperty("children").GetProperty("core")
                .GetProperty("materials").GetProperty("fusion")
                .GetProperty("mass");
            Assert.Equal(JsonValueKind.String, fusionMass.ValueKind);
            Assert.Equal("1200000000000000000", fusionMass.GetString());
        }

        var restored = BlueprintSerializer.Deserialize(json);
        Assert.NotNull(restored);
        Assert.True(BlueprintValidator.Validate(restored!, BlueprintRegistry.Default).IsValid);

        var flat = BlueprintValidator.FlattenTotalMaterials(restored!);
        foreach (var (sub, expected) in starMasses)
            Assert.Equal(expected, flat[sub]);

        var shipJson = BlueprintSerializer.Serialize(StarterShipBlueprintFactory.CreateStarterShip());
        var shipRestored = BlueprintSerializer.Deserialize(shipJson);
        Assert.NotNull(shipRestored);
        Assert.Equal(BlueprintRegistry.ShipStarterId, shipRestored!.BlueprintId);
        Assert.True(BlueprintValidator.Validate(shipRestored, BlueprintRegistry.Default).IsValid);
    }

    [Fact]
    public async Task GenesisSlotPopulator_populates_stars_planets_and_ships_matching_ledger_plan()
    {
        var configPath = FindGenesisConfig();
        Assert.NotNull(configPath);
        var config = GenesisConfig.Load(configPath);
        var entities = new List<WorldEntityRecord>
        {
            new() { Id = 1, TemplateName = EntityTemplates.Star, DisplayName = "S-1", X = 100_000, Y = 50_000 },
            new() { Id = 2, TemplateName = EntityTemplates.RockyPlanet, DisplayName = "P-1", X = 102_000, Y = 50_000 },
            new() { Id = 3, TemplateName = EntityTemplates.GasPlanet, DisplayName = "P-2", X = 105_000, Y = 50_000 },
            new() { Id = 4, TemplateName = EntityTemplates.PlayerShip, DisplayName = "SHP-1", X = 102_500, Y = 50_000 },
        };

        var compositions = GenesisComposition.Build(config, entities);
        var bodies = compositions
            .Select(pair => (new EntityId(pair.Key), pair.Value))
            .ToList();
        var plan = GenesisSynthesisPlanner.Build(bodies, GenesisComposition.Environments(config));
        var populated = GenesisSlotPopulator.Populate(entities, plan);

        Assert.Equal(4, populated.Count);
        foreach (var rec in populated)
        {
            Assert.NotEqual("{}", rec.SlotsJson);
            var node = BlueprintSerializer.Deserialize(rec.SlotsJson);
            Assert.NotNull(node);
            Assert.True(BlueprintValidator.Validate(node!, BlueprintRegistry.Default).IsValid);
        }

        Assert.Equal(CelestialBlueprintCatalog.StarBasicId, BlueprintSerializer.Deserialize(populated[0].SlotsJson)!.BlueprintId);
        Assert.Equal(CelestialBlueprintCatalog.PlanetBasicId, BlueprintSerializer.Deserialize(populated[1].SlotsJson)!.BlueprintId);
        Assert.Equal(CelestialBlueprintCatalog.PlanetBasicId, BlueprintSerializer.Deserialize(populated[2].SlotsJson)!.BlueprintId);
        Assert.Equal(BlueprintRegistry.ShipStarterId, BlueprintSerializer.Deserialize(populated[3].SlotsJson)!.BlueprintId);
    }

    private static string? FindGenesisConfig()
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
