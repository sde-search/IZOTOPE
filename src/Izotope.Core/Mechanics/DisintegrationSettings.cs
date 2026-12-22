using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Параметры закона «Расщепление» (reader/key disintegration).</summary>
public sealed record DisintegrationSettings(
    long RatePerHour,
    int YieldPermille,
    uint InputSubstance,
    uint OutputSubstance)
{
    public const long DefaultRatePerHour = 1200;
    public const int DefaultYieldPermille = 800;
    public const uint DefaultInputSubstance = 216;
    public const uint DefaultOutputSubstance = 101;

    public static IReadOnlyList<MechanicParameter> Schema { get; } =
    [
        new()
        {
            Name = "rate",
            Title = "Скорость переработки",
            Kind = MechanicParameterKind.Number,
            DefaultValue = DefaultRatePerHour.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Unit = "квант/ч",
            Description = "Базовая скорость переработки; умножается на max(1, полезная масса свойства).",
        },
        new()
        {
            Name = "yield_permille",
            Title = "КПД выхода",
            Kind = MechanicParameterKind.Number,
            DefaultValue = DefaultYieldPermille.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Unit = "‰",
            Description = "Доля входа, превращаемая в выход; остаток уходит в энтропию (1..1000).",
        },
        new()
        {
            Name = "input_substance",
            Title = "Входное вещество",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultInputSubstance.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Unit = "",
            Description = "Вещество-сырьё (по умолчанию T2 Slag 216).",
        },
        new()
        {
            Name = "output_substance",
            Title = "Выходное вещество",
            Kind = MechanicParameterKind.Ledger,
            DefaultValue = DefaultOutputSubstance.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Unit = "",
            Description = "Вещество-продукт (по умолчанию T1 Protium 101).",
        },
    ];

    public static DisintegrationSettings From(IReadOnlyDictionary<string, string>? parameters)
    {
        var p = parameters ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var rate = ParseLong(p, "rate", DefaultRatePerHour);
        var yield = Math.Clamp(ParseInt(p, "yield_permille", DefaultYieldPermille), 1, 1000);
        var input = ParseUInt(p, "input_substance", DefaultInputSubstance);
        var output = ParseUInt(p, "output_substance", DefaultOutputSubstance);
        return new DisintegrationSettings(rate < 0 ? 0 : rate, yield, input, output);
    }

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, string> parameters)
    {
        var errors = new List<string>();
        if (parameters.TryGetValue("rate", out var rawRate)
            && (!long.TryParse(rawRate, out var rate) || rate < 0))
            errors.Add("Параметр «Скорость переработки»: нужно целое неотрицательное число.");
        if (parameters.TryGetValue("yield_permille", out var rawYield)
            && (!int.TryParse(rawYield, out var yield) || yield < 1 || yield > 1000))
            errors.Add("Параметр «КПД выхода»: нужно целое 1..1000.");
        var input = DefaultInputSubstance;
        var output = DefaultOutputSubstance;
        if (parameters.TryGetValue("input_substance", out var rawInput))
        {
            if (!uint.TryParse(rawInput, out input)
                || !SubstanceLedgers.AllSubstances.Any(id => id.Value == input))
                errors.Add("Параметр «Входное вещество»: неизвестный LedgerId.");
        }
        if (parameters.TryGetValue("output_substance", out var rawOutput))
        {
            if (!uint.TryParse(rawOutput, out output)
                || !SubstanceLedgers.AllSubstances.Any(id => id.Value == output))
                errors.Add("Параметр «Выходное вещество»: неизвестный LedgerId.");
        }
        if (input == output)
            errors.Add("Входное и выходное вещества не могут совпадать.");
        return errors;
    }

    private static long ParseLong(IReadOnlyDictionary<string, string> p, string key, long fallback) =>
        p.TryGetValue(key, out var raw) && long.TryParse(raw, out var value) ? value : fallback;

    private static int ParseInt(IReadOnlyDictionary<string, string> p, string key, int fallback) =>
        p.TryGetValue(key, out var raw) && int.TryParse(raw, out var value) ? value : fallback;

    private static uint ParseUInt(IReadOnlyDictionary<string, string> p, string key, uint fallback) =>
        p.TryGetValue(key, out var raw) && uint.TryParse(raw, out var value) ? value : fallback;
}
