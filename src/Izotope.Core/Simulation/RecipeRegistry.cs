using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Реестр всех рецептов синтеза соединений.
/// Каждый рецепт проверяет инвариант суммы при создании.
/// </summary>
public static class RecipeRegistry
{
    /// <summary>Все рецепты, индексированные по LedgerId продукта.</summary>
    private static readonly Dictionary<LedgerId, SynthesisRecipe> Recipes = new()
    {
        [SubstanceLedgers.Protium]   = new(SubstanceLedgers.Protium,
            [(SubstanceLedgers.Impulse, 7), (SubstanceLedgers.Flow, 3)], 10),

        [SubstanceLedgers.Bullder]   = new(SubstanceLedgers.Bullder,
            [(SubstanceLedgers.Anchor, 5), (SubstanceLedgers.Boundary, 3), (SubstanceLedgers.Bond, 2)], 10),

        [SubstanceLedgers.Circuit]   = new(SubstanceLedgers.Circuit,
            [(SubstanceLedgers.Anchor, 4), (SubstanceLedgers.Signal, 4), (SubstanceLedgers.Impulse, 2)], 10),

        [SubstanceLedgers.Aqua]      = new(SubstanceLedgers.Aqua,
            [(SubstanceLedgers.Flow, 7), (SubstanceLedgers.Bond, 3)], 10),

        [SubstanceLedgers.Nebulite]  = new(SubstanceLedgers.Nebulite,
            [(SubstanceLedgers.Flow, 8), (SubstanceLedgers.Decay, 2)], 10),

        [SubstanceLedgers.Lithos]    = new(SubstanceLedgers.Lithos,
            [(SubstanceLedgers.Anchor, 70), (SubstanceLedgers.Decay, 15),
             (SubstanceLedgers.Signal, 10), (SubstanceLedgers.Anomaly, 5)], 100),

        [SubstanceLedgers.Substrate] = new(SubstanceLedgers.Substrate,
            [(SubstanceLedgers.Lithos, 30), (SubstanceLedgers.Aqua, 30),
             (SubstanceLedgers.Anchor, 20), (SubstanceLedgers.Boundary, 10),
             (SubstanceLedgers.Flow, 10)], 100),

        [SubstanceLedgers.Vita]      = new(SubstanceLedgers.Vita,
            [(SubstanceLedgers.Substrate, 90), (SubstanceLedgers.Decay, 10)], 100),

        [SubstanceLedgers.Helios]    = new(SubstanceLedgers.Helios,
            [(SubstanceLedgers.Impulse, 50), (SubstanceLedgers.Anchor, 25),
             (SubstanceLedgers.Signal, 15), (SubstanceLedgers.Decay, 10)], 100),
    };

    /// <summary>
    /// Возвращает рецепт для соединения, или null если это прекурсор.
    /// </summary>
    public static SynthesisRecipe? GetRecipe(LedgerId ledgerId)
    {
        return Recipes.TryGetValue(ledgerId, out var recipe) ? recipe : null;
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