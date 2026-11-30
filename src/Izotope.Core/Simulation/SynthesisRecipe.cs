using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Рецепт синтеза: набор ингредиентов (LedgerId + количество) → продукт.
/// Проверяется инвариант: сумма масс ингредиентов = масса продукта.
/// </summary>
public sealed class SynthesisRecipe
{
    /// <summary>ID продукта (LedgerId соединения 101..109).</summary>
    public LedgerId Product { get; }

    /// <summary>Ингредиенты: пары (LedgerId, количество).</summary>
    public IReadOnlyList<(LedgerId Substance, ulong Amount)> Inputs { get; }

    /// <summary>Выход: количество единиц продукта.</summary>
    public ulong OutputAmount { get; }

    /// <summary>Суммарная масса входов = суммарная масса выхода.</summary>
    public ulong TotalMass { get; }

    public SynthesisRecipe(
        LedgerId product,
        IReadOnlyList<(LedgerId Substance, ulong Amount)> inputs,
        ulong outputAmount)
    {
        Product = product;
        Inputs = inputs;
        OutputAmount = outputAmount;

        ulong total = 0;
        foreach (var (_, amt) in inputs)
            total += amt;

        if (total != outputAmount)
            throw new ArgumentException(
                $"Recipe invariant violation for {product}: " +
                $"sum of inputs ({total}) != output ({outputAmount})");

        TotalMass = total;
    }
}