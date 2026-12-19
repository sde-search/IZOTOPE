using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Параметры одной механики добычи `mining.tN`.</summary>
public readonly record struct MiningSettings(
    long RatePerHour,
    uint PowerSubstance,
    long MinRadiusDays,
    long MaxRadiusDays,
    long UnitsPerDay,
    string Target,
    string SubstancePick)
{
    private const long DefaultUnitsPerDay = 1000;

    private static readonly string[] TargetValues = ["any", "star", "planet"];
    private static readonly string[] TargetLabels = ["Любая сущность", "Звезда", "Планета"];
    private static readonly string[] PickValues = ["lowest", "highest", "richest"];
    private static readonly string[] PickLabels = ["Меньший LedgerId", "Больший LedgerId", "Больше всего в цели"];

    private static readonly IReadOnlyList<MechanicParameter> Tier1Schema = BuildSchema(1);
    private static readonly IReadOnlyList<MechanicParameter> Tier2Schema = BuildSchema(2);
    private static readonly IReadOnlyList<MechanicParameter> Tier3Schema = BuildSchema(3);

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
        var unitsPerDay = Number(parameters, "units_per_day", DefaultUnitsPerDay, randomizer, seed);
        if (unitsPerDay <= 0)
            unitsPerDay = DefaultUnitsPerDay;
        if (maxDays < minDays)
            maxDays = minDays;

        return new MiningSettings(
            rate,
            PowerSubstanceOf(tier, parameters),
            minDays,
            maxDays,
            unitsPerDay,
            Choice(parameters, "target", TargetValues, "any"),
            Choice(parameters, "substance_pick", PickValues, "lowest"));
    }

    public static IReadOnlyList<string> Validate(
        int tier,
        IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();

        var rate = ValidateNumber(
            parameters,
            "rate",
            "Скорость добычи",
            DefaultRate(tier),
            errors,
            value =>
            {
                if (value < 0)
                    errors.Add("Параметр «Скорость добычи»: не может быть отрицательной.");
            });

        var minDays = ValidateNumber(
            parameters,
            "min_radius_days",
            "Мин. радиус добычи",
            DefaultMinRadiusDays(tier),
            errors,
            value =>
            {
                if (value < 0)
                    errors.Add("Параметр «Мин. радиус добычи»: не может быть отрицательным.");
            });

        var maxDays = ValidateNumber(
            parameters,
            "max_radius_days",
            "Макс. радиус добычи",
            DefaultMaxRadiusDays(tier),
            errors,
            value =>
            {
                if (value < 0)
                    errors.Add("Параметр «Макс. радиус добычи»: не может быть отрицательным.");
            });

        _ = rate;

        ValidateNumber(
            parameters,
            "units_per_day",
            "Единиц в дне",
            DefaultUnitsPerDay,
            errors,
            value =>
            {
                if (value <= 0)
                    errors.Add("Параметр «Единиц в дне»: должен быть больше нуля.");
            });

        if (maxDays < minDays)
            errors.Add("Параметр «Макс. радиус добычи»: не меньше минимального.");

        if (parameters.TryGetValue("power_substance", out var powerRaw)
            && !string.IsNullOrWhiteSpace(powerRaw))
        {
            var powerText = powerRaw.Trim();
            if (!uint.TryParse(powerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var power)
                || !IsKnownSubstanceOfTier(power, tier))
            {
                errors.Add($"Параметр «Материал мощности»: нужен LedgerId вещества яруса {tier}.");
            }
        }

        if (parameters.TryGetValue("target", out var targetRaw)
            && !string.IsNullOrWhiteSpace(targetRaw)
            && !TargetValues.Contains(targetRaw.Trim(), StringComparer.Ordinal))
        {
            errors.Add("Параметр «Цели»: допустимые значения — any, star, planet.");
        }

        if (parameters.TryGetValue("substance_pick", out var pickRaw)
            && !string.IsNullOrWhiteSpace(pickRaw)
            && !PickValues.Contains(pickRaw.Trim(), StringComparer.Ordinal))
        {
            errors.Add("Параметр «Выбор вещества цели»: допустимые значения — lowest, highest, richest.");
        }

        return errors;
    }

    private static IReadOnlyList<MechanicParameter> BuildSchema(int tier) =>
    [
        new MechanicParameter
        {
            Name = "rate",
            Title = "Скорость добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = DefaultRate(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Сколько квантов в час добывает объект при полном покрытии свойства.",
        },
        new MechanicParameter
        {
            Name = "power_substance",
            Title = "Материал мощности",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultPowerSubstance(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Вещество яруса свойства, задающее мощность добытчика и радиус добычи.",
        },
        new MechanicParameter
        {
            Name = "min_radius_days",
            Title = "Мин. радиус добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "дн.",
            DefaultValue = DefaultMinRadiusDays(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Минимальный радиус добычи цели в днях пути — действует при нулевой доле материала мощности.",
        },
        new MechanicParameter
        {
            Name = "max_radius_days",
            Title = "Макс. радиус добычи",
            Kind = MechanicParameterKind.Number,
            Unit = "дн.",
            DefaultValue = DefaultMaxRadiusDays(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Максимальный радиус добычи цели в днях пути — действует при полной (100%) доле материала мощности.",
        },
        new MechanicParameter
        {
            Name = "units_per_day",
            Title = "Единиц в дне",
            Kind = MechanicParameterKind.Number,
            Unit = "ед.",
            DefaultValue = DefaultUnitsPerDay.ToString(CultureInfo.InvariantCulture),
            Description = "Сколько единиц координат в одном дне пути.",
        },
        new MechanicParameter
        {
            Name = "target",
            Title = "Цели",
            Kind = MechanicParameterKind.Select,
            Options = TargetValues,
            OptionLabels = TargetLabels,
            DefaultValue = "any",
            Description = "Какие цели разрешены: любая сущность кроме кораблей игроков, только звезда или только планета.",
        },
        new MechanicParameter
        {
            Name = "substance_pick",
            Title = "Выбор вещества цели",
            Kind = MechanicParameterKind.Select,
            Options = PickValues,
            OptionLabels = PickLabels,
            DefaultValue = "lowest",
            Description = "Какое вещество своего тира выбрать, если в цели их несколько.",
        },
    ];

    private static long Number(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        long fallback,
        IRandomizer randomizer,
        ulong seed)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        var value = RandomParameter.ResolveNumber(raw, randomizer, seed, fallback);
        return value < 0 ? fallback : value;
    }

    private static long ValidateNumber(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        string title,
        long fallback,
        List<string> errors,
        Action<long> check)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        var text = raw.Trim();
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            && !RandomParameter.TryParse(text, out _))
        {
            errors.Add($"Параметр «{title}»: нужно целое число или корректный RandomSpec.");
            return fallback;
        }

        var value = RandomParameter.ResolveNumber(text, Randomizer.Default, 0, fallback);
        check(value);
        return value;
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

    private static string Choice(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        IReadOnlyList<string> allowed,
        string fallback)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        var value = raw.Trim();
        return allowed.Contains(value, StringComparer.Ordinal) ? value : fallback;
    }
}
