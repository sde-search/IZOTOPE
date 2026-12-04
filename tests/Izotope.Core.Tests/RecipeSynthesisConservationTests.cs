using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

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

    private static UInt128 SumValues(IReadOnlyDictionary<LedgerId, UInt128> map)
    {
        UInt128 sum = UInt128.Zero;
        foreach (var v in map.Values)
            sum += v;
        return sum;
    }
}
