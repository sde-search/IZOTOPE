using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленное выравнивание и разложение одного шага рецепта по точной партии
/// <see cref="RecipeRegistry.GetExactBatch"/>: вложенные рецепты могут давать
/// минимальную партию, не кратную <see cref="SynthesisRecipe.OutputAmount"/>.
/// </summary>
public static class RecipeStepMath
{
    public static UInt128 AlignUp(LedgerId compound, UInt128 amount)
    {
        if (amount == UInt128.Zero)
            return UInt128.Zero;
        var (batchSize, _) = RecipeRegistry.GetExactBatch(compound);
        var remainder = amount % batchSize;
        return remainder == UInt128.Zero
            ? amount
            : amount + (batchSize - remainder);
    }

    /// <summary>
    /// Добавляет в <paramref name="target"/> непосредственные входы для производства
    /// <paramref name="amount"/> единиц <paramref name="compound"/>. Сумма добавленных
    /// количеств равна <paramref name="amount"/> (закон сохранения вещества).
    /// </summary>
    public static void ExpandOneStep(
        LedgerId compound,
        UInt128 amount,
        IDictionary<LedgerId, UInt128> target)
    {
        if (amount == UInt128.Zero)
            return;
        var recipe = RecipeRegistry.GetRecipe(compound)
            ?? throw new InvalidOperationException($"Missing recipe for compound {compound.Value}");
        var (batchSize, _) = RecipeRegistry.GetExactBatch(compound);
        if (batchSize == UInt128.Zero || amount % batchSize != UInt128.Zero)
            throw new InvalidOperationException(
                $"Compound {compound.Value} amount {amount} is not divisible by exact batch {batchSize}");

        var exactBatches = amount / batchSize;
        foreach (var (input, perOutput) in recipe.Inputs)
        {
            var weighted = (UInt128)perOutput * batchSize;
            if (weighted % recipe.OutputAmount != UInt128.Zero)
                throw new InvalidOperationException(
                    $"Recipe {compound.Value} input {input.Value}: exact batch {batchSize} is not integer per output {recipe.OutputAmount}");
            var perBatch = weighted / recipe.OutputAmount;
            var add = exactBatches * perBatch;
            if (add > UInt128.Zero)
                target[input] = target.TryGetValue(input, out var existing)
                    ? existing + add
                    : add;
        }
    }
}
