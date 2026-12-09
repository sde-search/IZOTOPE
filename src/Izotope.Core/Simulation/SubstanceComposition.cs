using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Доля вещества-цели внутри другого вещества по дереву рецептов.
/// Доли в промилле (1000 = 100%), считаются целочисленно и не создают квантов.
/// </summary>
public static class SubstanceComposition
{
    /// <summary>Шкала доли: 1000 = 100%.</summary>
    public const int ShareScale = 1000;

    /// <summary>Минимальная доля, при которой вещество считается содержащимся: 1%.</summary>
    public const int MinimumSharePermille = 10;

    private const int MaxDepth = 4;

    public static int SharePermille(LedgerId substance, LedgerId target) =>
        Share(substance, target, depth: 0, new HashSet<uint>());

    /// <summary>Вещество содержит цель, если её доля не меньше <see cref="MinimumSharePermille"/>.</summary>
    public static bool Contains(LedgerId substance, LedgerId target) =>
        PassesThreshold(SharePermille(substance, target));

    /// <summary>Порог срабатывания: 9‰ — нет, 10‰ и больше — да.</summary>
    public static bool PassesThreshold(int sharePermille) => sharePermille >= MinimumSharePermille;

    private static int Share(LedgerId substance, LedgerId target, int depth, HashSet<uint> visiting)
    {
        if (substance == target)
            return ShareScale;

        if (depth >= MaxDepth || !visiting.Add(substance.Value))
            return 0;

        try
        {
            var recipe = RecipeRegistry.GetRecipe(substance);
            if (recipe == null || recipe.OutputAmount == 0)
                return 0;

            ulong weighted = 0;
            foreach (var (input, amount) in recipe.Inputs)
            {
                if (amount == 0)
                    continue;
                var childShare = Share(input, target, depth + 1, visiting);
                if (childShare == 0)
                    continue;
                weighted += amount * (ulong)childShare;
            }

            if (weighted == 0)
                return 0;

            var share = weighted / recipe.OutputAmount;
            return share > ShareScale ? ShareScale : (int)share;
        }
        finally
        {
            visiting.Remove(substance.Value);
        }
    }
}
