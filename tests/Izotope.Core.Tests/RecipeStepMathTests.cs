using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class RecipeStepMathTests
{
    [Fact]
    public void Aligns_and_expands_204_by_exact_batch_without_loss()
    {
        var compound = new LedgerId(204);
        var (batchSize, _) = RecipeRegistry.GetExactBatch(compound);
        Assert.Equal(UInt128.Parse("25"), batchSize);
        Assert.Equal(UInt128.Parse("25"), RecipeStepMath.AlignUp(compound, UInt128.One));
        Assert.Equal(UInt128.Parse("25"), RecipeStepMath.AlignUp(compound, UInt128.Parse("25")));
        Assert.Equal(UInt128.Parse("50"), RecipeStepMath.AlignUp(compound, UInt128.Parse("26")));

        var inputs = new Dictionary<LedgerId, UInt128>();
        RecipeStepMath.ExpandOneStep(compound, batchSize, inputs);

        Assert.Equal(UInt128.Parse("10"), inputs[new LedgerId(105)]);
        Assert.Equal(UInt128.Parse("10"), inputs[new LedgerId(102)]);
        Assert.Equal(UInt128.Parse("5"), inputs[new LedgerId(104)]);
        Assert.Equal(batchSize, inputs.Values.Aggregate(UInt128.Zero, (sum, value) => sum + value));
    }

    [Fact]
    public void Every_compound_exact_batch_expands_to_the_same_precursors_without_loss()
    {
        foreach (var compound in SubstanceLedgers.AllSubstances)
        {
            if (RecipeRegistry.GetRecipe(compound) is null)
                continue;

            var (batchSize, precursors) = RecipeRegistry.GetExactBatch(compound);
            var inputs = new Dictionary<LedgerId, UInt128>();
            RecipeStepMath.ExpandOneStep(compound, batchSize, inputs);

            Assert.Equal(batchSize, inputs.Values.Aggregate(UInt128.Zero, (sum, value) => sum + value));

            var expanded = new Dictionary<LedgerId, UInt128>();
            foreach (var (input, amount) in inputs)
            {
                if (RecipeRegistry.GetRecipe(input) is null)
                {
                    expanded[input] = expanded.GetValueOrDefault(input, UInt128.Zero) + amount;
                    continue;
                }

                var (inputBatch, _) = RecipeRegistry.GetExactBatch(input);
                Assert.Equal(UInt128.Zero, amount % inputBatch);
                foreach (var (precursor, qty) in RecipeRegistry.FlattenToPrecursors(input, amount))
                    expanded[precursor] = expanded.GetValueOrDefault(precursor, UInt128.Zero) + qty;
            }

            Assert.Equal(precursors.Count, expanded.Count);
            foreach (var (precursor, qty) in precursors)
                Assert.Equal(qty, expanded[precursor]);
        }
    }

    [Fact]
    public void ExpandOneStep_rejects_amount_not_on_exact_batch()
    {
        var target = new Dictionary<LedgerId, UInt128>();
        Assert.Throws<InvalidOperationException>(
            () => RecipeStepMath.ExpandOneStep(new LedgerId(204), UInt128.Parse("26"), target));
        Assert.Empty(target);
    }
}
