using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Допустимые вещества добычи по тирам: 1 майнер = 1 вещество своего тира.
/// Шлак (216) в добычу не входит.
/// </summary>
public static class MiningSubstances
{
    private static readonly IReadOnlyList<LedgerId> AllowedTier2 =
        SubstanceLedgers.Tier2.Where(id => id != SubstanceLedgers.Slag).ToArray();

    public static IReadOnlyList<LedgerId> Allowed(int tier) => tier switch
    {
        1 => SubstanceLedgers.Tier1,
        2 => AllowedTier2,
        3 => SubstanceLedgers.Tier3,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Тир добычи должен быть 1, 2 или 3."),
    };

    public static bool IsAllowed(int tier, LedgerId substance)
    {
        if (tier is < 1 or > 3)
            return false;
        return Allowed(tier).Contains(substance);
    }

    /// <summary>Выбранное вещество, если оно допустимо для тира; иначе null (канал не добывает).</summary>
    public static LedgerId? ResolveSelected(int tier, uint? selected)
    {
        if (selected is not uint value)
            return null;
        var ledger = new LedgerId(value);
        return IsAllowed(tier, ledger) ? ledger : null;
    }

    /// <summary>
    /// Первое вещество свойства, допустимое для тира; иначе первое из белого списка тира.
    /// </summary>
    public static uint? PickDefault(int tier, IReadOnlyList<LedgerId> propertySubstances)
    {
        foreach (var substance in propertySubstances)
        {
            if (IsAllowed(tier, substance))
                return substance.Value;
        }

        var allowed = Allowed(tier);
        return allowed.Count > 0 ? allowed[0].Value : null;
    }

    /// <summary>Тир добычи (1..3) для допустимого вещества реестра; шлак и T0 дают false.</summary>
    public static bool TryTierOf(uint ledgerId, out int tier)
    {
        tier = 0;
        var ledger = new LedgerId(ledgerId);
        if (!SubstanceLedgers.AllSubstances.Contains(ledger))
            return false;
        var found = SubstanceLedgers.GetTier(ledger);
        if (found is < 1 or > 3 || !IsAllowed(found, ledger))
            return false;
        tier = found;
        return true;
    }

    public static bool TryTierOfKey(string? reader, out int tier, out string key)
    {
        var normalized = PropertyRules.NormalizeKey(reader);
        for (var candidate = 1; candidate <= 3; candidate++)
        {
            var candidateKey = MiningSettings.KeyForTier(candidate);
            if (!string.Equals(normalized, candidateKey, StringComparison.Ordinal))
                continue;
            tier = candidate;
            key = candidateKey;
            return true;
        }

        tier = 0;
        key = "";
        return false;
    }
}
