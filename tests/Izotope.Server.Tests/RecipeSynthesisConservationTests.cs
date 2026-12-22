using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;

using Izotope.Core.Storage;

namespace Izotope.Server.Tests;

public sealed class RecipeSynthesisConservationTests
{
    [Fact]
    public void Exact_batch_sums_to_batch_size_and_contains_only_precursors()
    {
        foreach (var compound in SubstanceLedgers.AllCompounds)
        {
            var (batchSize, precursors) = RecipeRegistry.GetExactBatch(compound);

            Assert.True(batchSize > UInt128.Zero);
            UInt128 sum = UInt128.Zero;
            foreach (var (prec, qty) in precursors)
            {
                Assert.InRange(prec.Value, 1u, 8u);
                Assert.True(qty > UInt128.Zero);
                sum += qty;
            }

            Assert.Equal(batchSize, sum);
        }
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1UL)]
    [InlineData(7UL)]
    [InlineData(17UL)]
    [InlineData(99UL)]
    [InlineData(105UL)]
    [InlineData(1000UL)]
    [InlineData(1234567UL)]
    [InlineData(999_999_999_999_999_997UL)]
    public void PlanSynthesis_conserves_every_quantum_with_entropy_for_all_compounds(ulong requested)
    {
        var amount = new UInt128(0, requested);

        foreach (var compound in SubstanceLedgers.AllCompounds)
        {
            var plan = RecipeRegistry.PlanSynthesis(compound, amount);

            Assert.Equal(amount, plan.ProducedAmount + plan.RemainderAmount);
            Assert.Equal(UInt128.Zero, plan.ProducedAmount % plan.BatchSize);
            Assert.True(plan.RemainderAmount < plan.BatchSize);

            var vaultSum = SumValues(plan.PrecursorsToVault);
            var entropySum = SumValues(plan.PrecursorsToEntropy);

            Assert.Equal(plan.ProducedAmount, vaultSum);
            Assert.Equal(plan.RemainderAmount, entropySum);
            Assert.Equal(amount, vaultSum + entropySum);
        }
    }

    [Fact]
    public void Nested_compound_vita_1000_does_not_lose_nested_lithos_remainder()
    {
        var plan = RecipeRegistry.PlanSynthesis(SubstanceLedgers.Vita, new UInt128(0, 1000));

        var vaultSum = SumValues(plan.PrecursorsToVault);
        var entropySum = SumValues(plan.PrecursorsToEntropy);

        Assert.Equal(plan.ProducedAmount, vaultSum);
        Assert.Equal(plan.RemainderAmount, entropySum);
        Assert.Equal(new UInt128(0, 1000), vaultSum + entropySum);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1UL)]
    [InlineData(17UL)]
    [InlineData(100UL)]
    [InlineData(999_999_999_999_999_997UL)]
    public void IntegerShareDistributor_conserves_total_mass(ulong total)
    {
        var mass = new UInt128(0, total);
        var shares = new (LedgerId, ulong)[]
        {
            (SubstanceLedgers.Lithos, 7),
            (SubstanceLedgers.Aqua, 2),
            (SubstanceLedgers.Substrate, 1),
        };

        var (parts, remainder) = IntegerShareDistributor.Distribute(mass, shares);

        UInt128 sum = UInt128.Zero;
        foreach (var (_, amt) in parts)
            sum += amt;

        Assert.Equal(mass, sum + remainder);

        var exact = IntegerShareDistributor.DistributeExact(
            mass,
            [(SubstanceLedgers.Anchor, 7), (SubstanceLedgers.Flow, 2), (SubstanceLedgers.Bond, 1)]);
        Assert.Equal(mass, SumValues(exact));
    }

    [Fact]
    public void Substance_registry_has_all_58_substances_across_4_tiers()
    {
        Assert.Equal(8, SubstanceLedgers.AllPrecursors.Count);
        Assert.Equal(12, SubstanceLedgers.Tier1.Count);
        Assert.Equal(16, SubstanceLedgers.Tier2.Count);
        Assert.Equal(22, SubstanceLedgers.Tier3.Count);
        Assert.Equal(50, SubstanceLedgers.AllCompounds.Count);
        Assert.Equal(58, SubstanceLedgers.AllSubstances.Count);

        foreach (var compound in SubstanceLedgers.AllCompounds)
            Assert.NotNull(RecipeRegistry.GetRecipe(compound));
    }

    [Fact]
    public void Genesis_synthesis_planner_conserves_mass_across_depths()
    {
        var config = new Izotope.Genesis.GenesisConfig
        {
            Seed = 42,
            StarterShipProtium = "10007", // некруглое число для проверки остатка в энтропию
            EntityMasses = new()
            {
                ["Star"] = "2000000000000000003",
                ["RockyPlanet"] = "170000000000000007",
                ["GasPlanet"] = "350000000000000011",
                ["PlayerShip"] = "5000013",
            },
            EnvironmentMasses = new()
            {
                ["315"] = "500000000000000019",
                ["319"] = "100000000000000023",
            },
        };

        var entities = new List<WorldEntityRecord>
        {
            new() { Id = 1000, TemplateName = "Star", DisplayName = "SYS-0001", X = 0, Y = 0 },
            new() { Id = 1001, TemplateName = "RockyPlanet", DisplayName = "RPL-0002", X = 1000, Y = 0 },
            new() { Id = 1002, TemplateName = "GasPlanet", DisplayName = "GPL-0003", X = 2000, Y = 0 },
            new() { Id = 1003, TemplateName = "PlayerShip", DisplayName = "SHP-0004", X = 3000, Y = 0 },
        };

        var compositions = GenesisComposition.Build(config, entities);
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

        Assert.True(t0Entropy > UInt128.Zero, "Non-round masses should produce non-zero entropy");
        Assert.Equal(t0Emission, t0Vault + t0Entropy + t0Direct);
        Assert.Equal(t0Vault, t1Mint);
        Assert.Equal(t1Vault, t2Mint);
        Assert.Equal(t2Vault, t3Mint);
        Assert.False(plan.MintToFreeSpace.ContainsKey(SubstanceLedgers.Slag));
    }

    private static UInt128 SumValues(IReadOnlyDictionary<LedgerId, UInt128> map)
    {
        UInt128 sum = UInt128.Zero;
        foreach (var value in map.Values)
            sum += value;
        return sum;
    }

    private static UInt128 SumTier(IReadOnlyDictionary<LedgerId, UInt128> values, int tier) =>
        values.Where(pair => SubstanceLedgers.GetTier(pair.Key) == tier)
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);

    private static UInt128 SumTier(
        IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> values,
        int tier) =>
        values.Where(item => SubstanceLedgers.GetTier(item.Substance) == tier)
            .Aggregate(UInt128.Zero, (sum, item) => sum + item.Amount);
}
