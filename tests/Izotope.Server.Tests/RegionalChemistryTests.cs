using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;
using Izotope.Infrastructure.Postgres;

using Izotope.Core.Storage;

namespace Izotope.Server.Tests;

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

        var compositions = GenesisComposition.Build(config, entities, profile);
        var bodies = compositions
            .Select(pair => (new EntityId(pair.Key), pair.Value))
            .ToList();
        var plan = GenesisSynthesisPlanner.Build(bodies, GenesisComposition.Environments(config));

        var t0Emission = SumTier(plan.Emission, 0);
        var t0Vault = SumTier(plan.ToVault, 0);
        var t0Entropy = SumTier(plan.Entropy, 0);
        var t0Direct = SumTier(plan.MintToEntity, 0);
        var t1Mint = SumTier(plan.MintToFreeSpace, 1) + SumTier(plan.MintToEntity, 1);
        var t1Vault = SumTier(plan.ToVault, 1);
        var t2Mint = SumTier(plan.MintToFreeSpace, 2) + SumTier(plan.MintToEntity, 2);
        var t2Vault = SumTier(plan.ToVault, 2);
        var t3Mint = SumTier(plan.MintToEntity, 3);

        Assert.Equal(t0Emission, t0Vault + t0Entropy + t0Direct);
        Assert.Equal(t0Vault, t1Mint);
        Assert.Equal(t1Vault, t2Mint);
        Assert.Equal(t2Vault, t3Mint);
    }

    private static UInt128 SumTier(IReadOnlyDictionary<LedgerId, UInt128> values, int tier) =>
        values.Where(pair => SubstanceLedgers.GetTier(pair.Key) == tier)
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);

    private static UInt128 SumTier(
        IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> values,
        int tier) =>
        values.Where(item => SubstanceLedgers.GetTier(item.Substance) == tier)
            .Aggregate(UInt128.Zero, (sum, item) => sum + item.Amount);

    private static Dictionary<LedgerId, ulong> ToMap(IReadOnlyList<(LedgerId Substance, ulong Weight)> list)
    {
        var d = new Dictionary<LedgerId, ulong>();
        foreach (var (s, w) in list) d[s] = w;
        return d;
    }
}
