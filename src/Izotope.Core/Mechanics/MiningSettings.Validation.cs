using System.Globalization;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

public readonly partial record struct MiningSettings
{
    public static IReadOnlyList<string> Validate(
        int tier,
        IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();

        ValidateNumber(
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
                if (value < 1)
                    errors.Add("Параметр «Мин. радиус добычи»: должен быть не меньше 1 дня.");
            });

        var maxDays = ValidateNumber(
            parameters,
            "max_radius_days",
            "Макс. радиус добычи",
            DefaultMaxRadiusDays(tier),
            errors,
            value =>
            {
                if (value < 1)
                    errors.Add("Параметр «Макс. радиус добычи»: должен быть не меньше 1 дня.");
            });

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
}
