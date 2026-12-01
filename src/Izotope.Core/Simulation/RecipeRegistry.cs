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
    /// Разворачивает рецепт до прекурсоров.
    /// Возвращает словарь: LedgerId прекурсора → общее количество.
    /// </summary>
    public static Dictionary<LedgerId, UInt128> FlattenToPrecursors(
        LedgerId compound, UInt128 amount)
    {
        var result = new Dictionary<LedgerId, UInt128>();

        void AddPrecursor(LedgerId id, UInt128 qty)
        {
            result[id] = result.GetValueOrDefault(id, UInt128.Zero) + qty;
        }

        var recipe = GetRecipe(compound);
        if (recipe == null)
        {
            // Это уже прекурсор
            AddPrecursor(compound, amount);
            return result;
        }

        // Множитель: сколько раз повторить рецепт
        // Рецепт выдаёт recipe.OutputAmount единиц за раз
        // amount единиц продукта = (amount / recipe.OutputAmount) раз
        // Остаток amount % OutputAmount пока не синтезируется.
        var times = amount / recipe.OutputAmount;

        foreach (var (sub, perUnit) in recipe.Inputs)
        {
            var total = (UInt128)perUnit * times;
            var recipe2 = GetRecipe(sub);

            if (recipe2 != null && sub.Value >= 101)
            {
                // Составной ингредиент — рекурсивно разворачиваем
                var nested = FlattenToPrecursors(sub, total);
                foreach (var (k, v) in nested)
                    AddPrecursor(k, v);
            }
            else
            {
                AddPrecursor(sub, total);
            }
        }

        // Остаток пока не обрабатываем (мелкие доли)
        return result;
    }
}