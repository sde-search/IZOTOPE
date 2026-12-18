using System.Collections.Concurrent;
using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Реестр всех рецептов синтеза соединений.
/// Каждый рецепт проверяет инвариант суммы при создании.
/// </summary>
public static class RecipeRegistry
{
    /// <summary>Все рецепты Ярусов 1–3, индексированные по LedgerId продукта (расчётные из кода).</summary>
    private static readonly Dictionary<LedgerId, SynthesisRecipe> BaseRecipes = BuildRegistry();

    /// <summary>Переопределённые рецепты (из файла игры).</summary>
    private static readonly ConcurrentDictionary<LedgerId, SynthesisRecipe> OverrideRecipes = new();

    private static Dictionary<LedgerId, SynthesisRecipe> BuildRegistry()
    {
        var dict = new Dictionary<LedgerId, SynthesisRecipe>(50);
        foreach (var recipe in Tier1Recipes.All.Concat(Tier2Recipes.All).Concat(Tier3Recipes.All))
            dict.Add(recipe.Product, recipe);
        return dict;
    }

    /// <summary>
    /// Возвращает рецепт для соединения, или null если это прекурсор.
    /// Сначала проверяет переопределения из файла, затем базовые рецепты.
    /// </summary>
    public static SynthesisRecipe? GetRecipe(LedgerId ledgerId)
    {
        if (OverrideRecipes.TryGetValue(ledgerId, out var overridden))
            return overridden;
        return BaseRecipes.TryGetValue(ledgerId, out var recipe) ? recipe : null;
    }

    /// <summary>
    /// Устанавливает переопределение рецепта для вещества.
    /// </summary>
    public static void SetOverride(LedgerId product, List<(LedgerId Substance, ulong Amount)> inputs, ulong outputAmount)
    {
        OverrideRecipes[product] = new SynthesisRecipe(product, inputs, outputAmount);
    }

    /// <summary>
    /// Удаляет переопределение рецепта, возвращая расчётный из кода.
    /// </summary>
    public static void RemoveOverride(LedgerId product)
    {
        OverrideRecipes.TryRemove(product, out _);
    }

    /// <summary>
    /// Проверяет, есть ли переопределение рецепта для вещества.
    /// </summary>
    public static bool HasOverride(LedgerId product)
    {
        return OverrideRecipes.ContainsKey(product);
    }

    /// <summary>
    /// Вычисляет точный минимальный размер партии (BatchSize) и разложение
    /// одной партии на прекурсоры без остатка. Инвариант: сумма прекурсоров == BatchSize.
    /// </summary>
    public static (UInt128 BatchSize, IReadOnlyDictionary<LedgerId, UInt128> Precursors) GetExactBatch(
        LedgerId compound)
    {
        var recipe = GetRecipe(compound);
        if (recipe == null)
        {
            return (UInt128.One, new Dictionary<LedgerId, UInt128> { [compound] = UInt128.One });
        }

        var expandedInputs = new List<(UInt128 InputAmount, UInt128 SubBatch, IReadOnlyDictionary<LedgerId, UInt128> SubPrecursors)>(recipe.Inputs.Count);
        UInt128 multiplier = UInt128.One;

        foreach (var (sub, perUnit) in recipe.Inputs)
        {
            var (subBatch, subPrecursors) = GetExactBatch(sub);
            var inputAmt = (UInt128)perUnit;
            var need = subBatch / Gcd(inputAmt, subBatch);
            multiplier = Lcm(multiplier, need);
            expandedInputs.Add((inputAmt, subBatch, subPrecursors));
        }

        var batchSize = multiplier * recipe.OutputAmount;
        var totals = new Dictionary<LedgerId, UInt128>();

        foreach (var (inputAmt, subBatch, subPrecursors) in expandedInputs)
        {
            var subBatches = (multiplier * inputAmt) / subBatch;
            foreach (var (prec, qty) in subPrecursors)
            {
                totals[prec] = totals.GetValueOrDefault(prec, UInt128.Zero) + qty * subBatches;
            }
        }

        // Сокращаем партию на общий НОД, чтобы получить минимальный неделимый квант
        var commonDivisor = batchSize;
        foreach (var qty in totals.Values)
            commonDivisor = Gcd(commonDivisor, qty);

        if (commonDivisor > UInt128.One)
        {
            batchSize /= commonDivisor;
            foreach (var key in totals.Keys.ToList())
                totals[key] /= commonDivisor;
        }

        return (batchSize, totals);
    }

    /// <summary>
    /// Строит точный план синтеза requestedAmount единиц соединения:
    /// кратная часть идёт в SYNTHESIS_VAULT (производится ровно ProducedAmount),
    /// неделимый остаток раскладывается по прекурсорам в ENTROPY_SINK.
    /// </summary>
    public static SynthesisPlan PlanSynthesis(LedgerId compound, UInt128 requestedAmount)
    {
        var (batchSize, perBatch) = GetExactBatch(compound);
        var batches = requestedAmount / batchSize;
        var produced = batches * batchSize;
        var remainder = requestedAmount - produced;

        var toVault = new Dictionary<LedgerId, UInt128>();
        if (batches > UInt128.Zero)
        {
            foreach (var (prec, qty) in perBatch)
            {
                var amount = qty * batches;
                if (amount > UInt128.Zero)
                    toVault[prec] = amount;
            }
        }

        IReadOnlyDictionary<LedgerId, UInt128> toEntropy;
        if (remainder > UInt128.Zero)
        {
            var shares = perBatch
                .OrderBy(kv => kv.Key.Value)
                .Select(kv => (kv.Key, kv.Value))
                .ToList();
            toEntropy = IntegerShareDistributor.DistributeExact(remainder, shares);
        }
        else
        {
            toEntropy = new Dictionary<LedgerId, UInt128>();
        }

        return new SynthesisPlan(
            compound,
            requestedAmount,
            batchSize,
            produced,
            remainder,
            toVault,
            toEntropy);
    }

    /// <summary>
    /// Разворачивает рецепт до прекурсоров (только производимая кратная часть).
    /// Для учёта остатков в энтропию используйте <see cref="PlanSynthesis"/>.
    /// </summary>
    public static Dictionary<LedgerId, UInt128> FlattenToPrecursors(
        LedgerId compound, UInt128 amount)
    {
        var plan = PlanSynthesis(compound, amount);
        return new Dictionary<LedgerId, UInt128>(plan.PrecursorsToVault);
    }

    private static UInt128 Gcd(UInt128 a, UInt128 b)
    {
        while (b != UInt128.Zero)
        {
            var t = a % b;
            a = b;
            b = t;
        }
        return a;
    }

    private static UInt128 Lcm(UInt128 a, UInt128 b)
    {
        if (a == UInt128.Zero || b == UInt128.Zero)
            return UInt128.Zero;
        return (a / Gcd(a, b)) * b;
    }
}