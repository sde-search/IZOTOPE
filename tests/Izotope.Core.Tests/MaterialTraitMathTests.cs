using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class MaterialTraitMathTests
{
    [Fact]
    public void Ferrum_matches_the_weighted_precursor_recipe()
    {
        var traits = MaterialTraitRegistry.Baseline;
        var recipe = RecipeOf(SubstanceLedgers.Ferrum);
        var averaged = MaterialTraitMath.Weighted(recipe);
        var stored = traits.GetTraits(SubstanceLedgers.Ferrum);
        Assert.Equal(stored, averaged);
    }

    [Fact]
    public void Trait_outside_the_scale_is_rejected()
    {
        var ok = MaterialTraitMath.TryCreate(0, 1000, 10, 10, 10, 10, 10, 10, out _, out _);
        var bad = MaterialTraitMath.TryCreate(1001, 0, 0, 0, 0, 0, 0, 0, out _, out var error);
        Assert.True(ok);
        Assert.False(bad);
        Assert.NotNull(error);
    }

    private static List<(MaterialTraits Traits, ulong Amount)> RecipeOf(LedgerId id)
    {
        var recipe = Izotope.Core.Simulation.RecipeRegistry.GetRecipe(id);
        Assert.NotNull(recipe);
        var traits = MaterialTraitRegistry.Baseline;
        return recipe.Inputs.Select(input => (traits.GetTraits(input.Substance), input.Amount)).ToList();
    }
}
