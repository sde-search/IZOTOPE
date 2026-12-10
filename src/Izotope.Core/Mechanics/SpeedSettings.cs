using System.Globalization;

namespace Izotope.Core.Mechanics;

/// <summary>Параметры закона скорости из свойства `speed`.</summary>
public sealed record SpeedSettings(
    long Base,
    long Min,
    long Max,
    long ReferenceMass,
    string MassMode,
    string Curve,
    long UsefulFactor,
    long CargoPenalty)
{
    public static SpeedSettings Defaults { get; } =
        new(42, 1, 420, 1000, "total", "ratio", 1000, 0);

    public static SpeedSettings From(
        IReadOnlyDictionary<string, string>? parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        parameters ??= new Dictionary<string, string>();
        randomizer ??= Randomizer.Default;
        return new SpeedSettings(
            Number(parameters, "base", Defaults.Base, randomizer, seed),
            Number(parameters, "min", Defaults.Min, randomizer, seed),
            Number(parameters, "max", Defaults.Max, randomizer, seed),
            Number(parameters, "reference_mass", Defaults.ReferenceMass, randomizer, seed),
            Value(parameters, "mass_mode", Defaults.MassMode),
            Value(parameters, "curve", Defaults.Curve),
            Number(parameters, "useful_factor", Defaults.UsefulFactor, randomizer, seed),
            Number(parameters, "cargo_penalty", Defaults.CargoPenalty, randomizer, seed));
    }

    public static IReadOnlyList<string> Validate(IReadOnlyDictionary<string, string>? parameters)
    {
        var settings = From(parameters);
        var errors = new List<string>();
        if (settings.Base < 0)
            errors.Add("Параметр «Базовая скорость»: не может быть отрицательным.");
        if (settings.Min < 0)
            errors.Add("Параметр «Минимум»: не может быть отрицательным.");
        if (settings.Max < settings.Min)
            errors.Add("Параметр «Максимум»: должен быть не меньше минимума.");
        if (settings.ReferenceMass <= 0)
            errors.Add("Параметр «Эталонная масса»: должна быть больше нуля.");
        if (settings.UsefulFactor is < 0 or > 1000)
            errors.Add("Параметр «Доля полезной массы»: от 0 до 1000.");
        if (settings.CargoPenalty is < 0 or > 1000)
            errors.Add("Параметр «Штраф за груз»: от 0 до 1000.");
        if (settings.MassMode is not ("total" or "dry" or "withoutCargo"))
            errors.Add("Параметр «Что считать массой»: total, dry или withoutCargo.");
        if (settings.Curve is not ("ratio" or "amount" or "sqrt"))
            errors.Add("Параметр «Кривая»: ratio, amount или sqrt.");
        return errors;
    }

    private static string Value(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        string fallback) =>
        parameters.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : fallback;

    private static long Number(
        IReadOnlyDictionary<string, string> parameters,
        string name,
        long fallback,
        IRandomizer randomizer,
        ulong seed) =>
        parameters.TryGetValue(name, out var value)
            ? RandomParameter.ResolveNumber(value, randomizer, seed, fallback)
            : fallback;
}
