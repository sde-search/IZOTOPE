using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;
using Izotope.Infrastructure.Postgres;

using Izotope.Core.Storage;

namespace Izotope.Core.Tests;

public sealed class RegionalChemistryTests
{
    [Fact]
    public void Composition_weights_always_sum_to_1000()
    {
        var hotspots = new[]
        {
            new RareHotspot(1_000_000, 0, 200_000, 0),
            new RareHotspot(-2_000_000, 1_500_000, 200_000, 1),
        };
        var profile = new RegionalCompositionProfile(42, 5_000_000, 450_000, hotspots);

        var coords = new (long X, long Y)[]
        {
            (0, 0), (1_000_000, 0), (-2_000_000, 1_500_000), (4_800_000, -1_000_000),
        };

        foreach (var tpl in new[] { "Star", "RockyPlanet", "GasPlanet" })
        {
            foreach (var (x, y) in coords)
            {
                var shares = profile.GetComposition(tpl, x, y);
                ulong sum = 0;
                foreach (var (_, w) in shares)
                    sum += w;
                Assert.Equal(1000UL, sum);
            }
        }
    }

    [Fact]
    public void Radial_gradient_makes_core_hotter_and_rim_icier()
    {
        var profile = new RegionalCompositionProfile(42, 5_000_000, 450_000, []);

        var coreStar = ToMap(profile.GetComposition("Star", 10_000, 10_000));
        var rimStar = ToMap(profile.GetComposition("Star", 4_800_000, 0));
        Assert.True(coreStar[SubstanceLedgers.SolarCore] > rimStar[SubstanceLedgers.SolarCore]);
        Assert.True(rimStar[SubstanceLedgers.DwarfAsh] > coreStar[SubstanceLedgers.DwarfAsh]);

        var coreRock = ToMap(profile.GetComposition("RockyPlanet", 10_000, 10_000));
        var rimRock = ToMap(profile.GetComposition("RockyPlanet", 4_800_000, 0));
        Assert.True(rimRock.GetValueOrDefault(SubstanceLedgers.Permafrost) > coreRock.GetValueOrDefault(SubstanceLedgers.Permafrost));
    }

    [Fact]
    public void Rare_substances_are_zero_outside_hotspots_and_present_inside()
    {
        var hotspots = new[]
        {
            new RareHotspot(2_000_000, 0, 200_000, 0), // QuantumRift
            new RareHotspot(-2_000_000, 0, 200_000, 1), // SupernovaScar
        };
        var profile = new RegionalCompositionProfile(42, 5_000_000, 450_000, hotspots);

        // Вне очагов (далеко от обоих центров)
        var starOut = ToMap(profile.GetComposition("Star", 0, 2_000_000));
        var gasOut = ToMap(profile.GetComposition("GasPlanet", 0, 2_000_000));
        var rockOut = ToMap(profile.GetComposition("RockyPlanet", 0, 2_000_000));
        Assert.False(starOut.ContainsKey(SubstanceLedgers.MagnetarCrust));
        Assert.False(gasOut.ContainsKey(SubstanceLedgers.MetallicHydrogen));
        Assert.False(rockOut.ContainsKey(SubstanceLedgers.RadShale));

        // Внутри QuantumRift
        var starRift = ToMap(profile.GetComposition("Star", 2_000_000, 0));
        var gasRift = ToMap(profile.GetComposition("GasPlanet", 2_000_000, 0));
        Assert.True(starRift.GetValueOrDefault(SubstanceLedgers.MagnetarCrust) > 0);
        Assert.True(gasRift.GetValueOrDefault(SubstanceLedgers.MetallicHydrogen) > 0);

        // Внутри SupernovaScar
        var rockScar = ToMap(profile.GetComposition("RockyPlanet", -2_000_000, 0));
        Assert.True(rockScar.GetValueOrDefault(SubstanceLedgers.RadShale) > 0);
    }

    [Fact]
    public void Regional_chemistry_preserves_4_epoch_conservation()
    {
        var config = new GenesisConfig
        {
            Seed = 42,
            StarterShipProtium = "10000",
            EntityMasses = new()
            {
                ["Star"] = "2000000000000000000",
                ["RockyPlanet"] = "170000000000000000",
                ["GasPlanet"] = "350000000000000000",
                ["PlayerShip"] = "5000000",
            },
        };
        var hotspots = new[] { new RareHotspot(1_000_000, 0, 250_000, 0), new RareHotspot(-1_000_000, 0, 250_000, 1) };
        var profile = new RegionalCompositionProfile(42, 5_000_000, 450_000, hotspots);

        var entities = new List<WorldEntityRecord>
        {
            new() { Id = 1000, TemplateName = "Star", DisplayName = "SYS-1", X = 1_000_000, Y = 0 },
            new() { Id = 1001, TemplateName = "RockyPlanet", DisplayName = "RPL-2", X = -1_000_000, Y = 0 },
            new() { Id = 1002, TemplateName = "GasPlanet", DisplayName = "GPL-3", X = 4_000_000, Y = 500_000 },
            new() { Id = 1003, TemplateName = "PlayerShip", DisplayName = "SHP-4", X = 1_002_000, Y = 0 },
        };

        var plan = LayeredGenesisPlanner.Build(config, entities, profile);

        var t0Vault = plan.Tier0ToVault.Values.Aggregate(UInt128.Zero, (a, b) => a + b);
        var t0Entropy = plan.PrecursorEntropy.Values.Aggregate(UInt128.Zero, (a, b) => a + b);
        var t0Emission = plan.PrecursorEmission.Values.Aggregate(UInt128.Zero, (a, b) => a + b);
        var t1Mint = plan.Tier1MintToFreeSpace.Values.Aggregate(UInt128.Zero, (a, b) => a + b)
                   + plan.Tier1DirectRecipients.Aggregate(UInt128.Zero, (a, x) => a + x.Amount);
        var t1Vault = plan.Tier1ToVault.Values.Aggregate(UInt128.Zero, (a, b) => a + b);
        var t2Mint = plan.Tier2MintToFreeSpace.Values.Aggregate(UInt128.Zero, (a, b) => a + b)
                   + plan.Tier2DirectRecipients.Aggregate(UInt128.Zero, (a, x) => a + x.Amount);
        var t2Vault = plan.Tier2ToVault.Values.Aggregate(UInt128.Zero, (a, b) => a + b);
        var t3Mint = plan.Tier3Recipients.Aggregate(UInt128.Zero, (a, x) => a + x.Amount);

        Assert.Equal(t0Emission, t0Vault + t0Entropy);
        Assert.Equal(t0Vault, t1Mint);
        Assert.Equal(t1Vault, t2Mint);
        Assert.Equal(t2Vault, t3Mint);
    }

    private static Dictionary<LedgerId, ulong> ToMap(IReadOnlyList<(LedgerId Substance, ulong Weight)> list)
    {
        var d = new Dictionary<LedgerId, ulong>();
        foreach (var (s, w) in list) d[s] = w;
        return d;
    }
}
