using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>Параметры одной механики производства `craft.tN`.</summary>
public readonly record struct CraftSettings(
    long RatePerHour,
    uint SpeedSubstance,
    long SpeedCoefficientPermille,
    uint FuelSubstance,
    uint WasteSubstance,
    long FuelPerHour)
{
    public const uint DefaultSpeedSubstance = 209;
    public const long DefaultSpeedCoefficientPermille = 500;
    public const uint DefaultFuelSubstance = 101;
    public const uint DefaultWasteSubstance = 216;

    private static readonly IReadOnlyList<MechanicParameter> Tier1Schema = BuildSchema(1);
    private static readonly IReadOnlyList<MechanicParameter> Tier2Schema = BuildSchema(2);
    private static readonly IReadOnlyList<MechanicParameter> Tier3Schema = BuildSchema(3);

    public static bool IsKnownTier(int tier) => tier is 1 or 2 or 3;

    public static string KeyForTier(int tier)
    {
        EnsureTier(tier);
        return $"craft.t{tier}";
    }

    public static long DefaultRate(int tier) => tier switch
    {
        1 => 60,
        2 => 120,
        3 => 240,
        _ => throw TierOutOfRange(tier),
    };

    public static long DefaultFuelPerHour(int tier) => tier switch
    {
        1 => 1,
        2 => 2,
        3 => 4,
        _ => throw TierOutOfRange(tier),
    };

    public static IReadOnlyList<MechanicParameter> SchemaFor(int tier) => tier switch
    {
        1 => Tier1Schema,
        2 => Tier2Schema,
        3 => Tier3Schema,
        _ => throw TierOutOfRange(tier),
    };

    public static CraftSettings From(
        int tier,
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        EnsureTier(tier);
        randomizer ??= Randomizer.Default;

        var rate = Number(parameters, "rate", DefaultRate(tier), randomizer, seed);
        var coefficient = Number(
            parameters,
            "speed_coefficient_permille",
            DefaultSpeedCoefficientPermille,
            randomizer,
            seed);
        var fuelPerHour = Number(parameters, "fuel_per_hour", DefaultFuelPerHour(tier), randomizer, seed);

        var speedSubstance = SubstanceOf(parameters, "speed_substance", DefaultSpeedSubstance);
        var fuelSubstance = SubstanceOf(parameters, "fuel_substance", DefaultFuelSubstance);
        var wasteSubstance = SubstanceOf(parameters, "waste_substance", DefaultWasteSubstance);
        if (fuelSubstance == wasteSubstance)
        {
            fuelSubstance = DefaultFuelSubstance;
            wasteSubstance = DefaultWasteSubstance;
        }

        return new CraftSettings(
            rate,
            speedSubstance,
            coefficient,
            fuelSubstance,
            wasteSubstance,
            fuelPerHour);
    }

    public static IReadOnlyList<string> Validate(
        int tier,
        IReadOnlyDictionary<string, string> parameters)
    {
        EnsureTier(tier);
        var errors = new List<string>();

        ValidateNumber(
            parameters,
            "rate",
            "Скорость производства",
            DefaultRate(tier),
            errors,
            value =>
            {
                if (value < 0)
                    errors.Add("Параметр «Скорость производства»: не может быть отрицательной.");
            });

        ValidateNumber(
            parameters,
            "speed_coefficient_permille",
            "Коэффициент скорости",
            DefaultSpeedCoefficientPermille,
            errors,
            value =>
            {
                if (value < 0)
                    errors.Add("Параметр «Коэффициент скорости»: не может быть отрицательным.");
            });

        ValidateNumber(
            parameters,
            "fuel_per_hour",
            "Расход топлива",
            DefaultFuelPerHour(tier),
            errors,
            value =>
            {
                if (value < 0)
                    errors.Add("Параметр «Расход топлива»: не может быть отрицательным.");
            });

        ValidateLedger(parameters, "speed_substance", "Материал скорости", errors);
        ValidateLedger(parameters, "fuel_substance", "Топливо", errors);
        ValidateLedger(parameters, "waste_substance", "Отход сгорания", errors);

        var fuel = SubstanceOf(parameters, "fuel_substance", DefaultFuelSubstance);
        var waste = SubstanceOf(parameters, "waste_substance", DefaultWasteSubstance);
        if (fuel == waste)
            errors.Add("Топливо и отход сгорания не могут быть одним веществом.");
        else if (!SamePrecursors(fuel, waste))
            errors.Add("Топливо и отход должны сохранять прекурсоры.");

        return errors;
    }

    private static bool SamePrecursors(uint fuelSubstance, uint wasteSubstance)
    {
        var (fuelBatch, fuelPrecursors) = RecipeRegistry.GetExactBatch(new LedgerId(fuelSubstance));
        var (wasteBatch, wastePrecursors) = RecipeRegistry.GetExactBatch(new LedgerId(wasteSubstance));

        foreach (var ledger in fuelPrecursors.Keys.Concat(wastePrecursors.Keys).Distinct())
        {
            var fuelCount = fuelPrecursors.GetValueOrDefault(ledger);
            var wasteCount = wastePrecursors.GetValueOrDefault(ledger);
            try
            {
                if (checked(fuelCount * wasteBatch) != checked(wasteCount * fuelBatch))
                    return false;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        return true;
    }

    private static IReadOnlyList<MechanicParameter> BuildSchema(int tier) =>
    [
        new MechanicParameter
        {
            Name = "rate",
            Title = "Скорость производства",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = DefaultRate(tier).ToString(CultureInfo.InvariantCulture),
            Description = $"Базовая масса, обрабатываемая за час при полном покрытии канала craft.t{tier}, квант/ч.",
        },
        new MechanicParameter
        {
            Name = "speed_substance",
            Title = "Материал скорости",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultSpeedSubstance.ToString(CultureInfo.InvariantCulture),
            Description = "Вещество (общий T2_Overclock 209), доля массы которого в кормящих ячейках ускоряет производство.",
        },
        new MechanicParameter
        {
            Name = "speed_coefficient_permille",
            Title = "Коэффициент скорости",
            Kind = MechanicParameterKind.Number,
            Unit = "‰",
            DefaultValue = DefaultSpeedCoefficientPermille.ToString(CultureInfo.InvariantCulture),
            Description = "Прибавка к скорости от доли материала скорости: множитель = 1000 + доля_‰ × коэффициент / 1000; при доле 1000 и коэффициенте 1000 — ×2, при 0 — без влияния.",
        },
        new MechanicParameter
        {
            Name = "fuel_substance",
            Title = "Топливо",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultFuelSubstance.ToString(CultureInfo.InvariantCulture),
            Description = "Что сжигается (Protium 101): на корабле из бака, на базе/планете из свободного трюма.",
        },
        new MechanicParameter
        {
            Name = "waste_substance",
            Title = "Отход сгорания",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultWasteSubstance.ToString(CultureInfo.InvariantCulture),
            Description = "Во что превращается топливо 1:1 (Slag 216); масса сохраняется.",
        },
        new MechanicParameter
        {
            Name = "fuel_per_hour",
            Title = "Расход топлива",
            Kind = MechanicParameterKind.Number,
            Unit = "квант/ч",
            DefaultValue = DefaultFuelPerHour(tier).ToString(CultureInfo.InvariantCulture),
            Description = "Сколько топлива сжигается за каждый час активного производства; при нехватке станок стоит, прогресс ждёт пополнения.",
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

    private static void ValidateNumber(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        string title,
        long fallback,
        List<string> errors,
        Action<long> check)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return;

        var text = raw.Trim();
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            && !RandomParameter.TryParse(text, out _))
        {
            errors.Add($"Параметр «{title}»: нужно целое число или корректный RandomSpec.");
            return;
        }

        var value = RandomParameter.ResolveNumber(text, Randomizer.Default, 0, fallback);
        check(value);
    }

    private static void ValidateLedger(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        string title,
        List<string> errors)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return;

        var text = raw.Trim();
        if (!uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            || !SubstanceLedgers.AllSubstances.Contains(new LedgerId(id)))
        {
            errors.Add($"Параметр «{title}»: нужен LedgerId вещества из реестра.");
        }
    }

    private static uint SubstanceOf(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        uint fallback)
    {
        if (!parameters.TryGetValue(name, out var raw) || string.IsNullOrWhiteSpace(raw))
            return fallback;

        if (!uint.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            return fallback;

        var ledger = new LedgerId(id);
        return SubstanceLedgers.AllSubstances.Contains(ledger) ? id : fallback;
    }

    private static void EnsureTier(int tier)
    {
        if (!IsKnownTier(tier))
            throw TierOutOfRange(tier);
    }

    private static ArgumentOutOfRangeException TierOutOfRange(int tier) =>
        new(nameof(tier), tier, "Тир производства должен быть 1, 2 или 3.");
}
