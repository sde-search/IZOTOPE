using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Параметры одной механики добычи `mining.tN`.</summary>
public readonly partial record struct MiningSettings(
    long RatePerHour,
    uint PowerSubstance,
    long MinRadiusDays,
    long MaxRadiusDays,
    long UnitsPerDay,
    string Target,
    string SubstancePick)
{
    private const long DefaultUnitsPerDay = 1000;

    public static string KeyForTier(int tier) => $"mining.t{tier}";

    public static long DefaultRate(int tier) => tier switch
    {
        1 => 10,
        2 => 50,
        3 => 100,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Тир добычи должен быть 1, 2 или 3."),
    };

    public static long DefaultMinRadiusDays(int tier) => tier switch
    {
        1 or 2 or 3 => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Тир добычи должен быть 1, 2 или 3."),
    };

    public static long DefaultMaxRadiusDays(int tier) => tier switch
    {
        1 => 1,
        2 => 5,
        3 => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Тир добычи должен быть 1, 2 или 3."),
    };

    public static uint DefaultPowerSubstance(int tier) => tier switch
    {
        1 => 110,
        2 => 206,
        3 => 321,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Тир добычи должен быть 1, 2 или 3."),
    };

    public static IReadOnlyList<MechanicParameter> SchemaFor(int tier) => tier switch
    {
        1 => Tier1Schema,
        2 => Tier2Schema,
        3 => Tier3Schema,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Тир добычи должен быть 1, 2 или 3."),
    };

    public static MiningSettings From(
        int tier,
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        randomizer ??= Randomizer.Default;

        var rate = Number(parameters, "rate", DefaultRate(tier), randomizer, seed);
        var minDays = Number(parameters, "min_radius_days", DefaultMinRadiusDays(tier), randomizer, seed);
        var maxDays = Number(parameters, "max_radius_days", DefaultMaxRadiusDays(tier), randomizer, seed);
        if (minDays < 1)
            minDays = DefaultMinRadiusDays(tier);
        if (maxDays < 1)
            maxDays = DefaultMaxRadiusDays(tier);
        if (maxDays < minDays)
            maxDays = minDays;

        var unitsPerDay = Number(parameters, "units_per_day", DefaultUnitsPerDay, randomizer, seed);
        if (unitsPerDay <= 0)
            unitsPerDay = DefaultUnitsPerDay;

        return new MiningSettings(
            rate,
            PowerSubstanceOf(tier, parameters),
            minDays,
            maxDays,
            unitsPerDay,
            Choice(parameters, "target", TargetValues, "any"),
            Choice(parameters, "substance_pick", PickValues, "lowest"));
    }

    private static uint PowerSubstanceOf(
        int tier,
        IReadOnlyDictionary<string, string> parameters)
    {
        var fallback = DefaultPowerSubstance(tier);
        if (!parameters.TryGetValue("power_substance", out var raw)
            || string.IsNullOrWhiteSpace(raw))
            return fallback;

        if (!uint.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            return fallback;

        return IsKnownSubstanceOfTier(id, tier) ? id : fallback;
    }

    private static bool IsKnownSubstanceOfTier(uint id, int tier)
    {
        if (id == SubstanceLedgers.Slag.Value)
            return false;
        var ledger = new LedgerId(id);
        if (!SubstanceLedgers.AllSubstances.Contains(ledger))
            return false;
        return SubstanceLedgers.GetTier(ledger) == tier;
    }
}
