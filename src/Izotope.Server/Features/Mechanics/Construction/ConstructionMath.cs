using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Целочисленная арифметика очереди: состав, прогресс, модификаторы.</summary>
public static class ConstructionMath
{
    public static IReadOnlyDictionary<uint, UInt128> ExpectedComponents(BlueprintInfo blueprint)
    {
        var result = new Dictionary<uint, UInt128>();
        foreach (var cell in blueprint.Cells)
        {
            result.TryGetValue(cell.LedgerId.Value, out var mass);
            result[cell.LedgerId.Value] = mass + cell.Mass;
        }

        return result;
    }

    public static bool TryParseComponents(
        string? json,
        out Dictionary<uint, UInt128> components)
    {
        components = [];
        if (string.IsNullOrWhiteSpace(json))
            return false;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!uint.TryParse(property.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ledger))
                    return false;
                if (property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
                    return false;
                if (!UInt128.TryParse(
                        property.Value.ValueKind == JsonValueKind.String
                            ? property.Value.GetString()
                            : property.Value.GetRawText(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var mass)
                    || mass == UInt128.Zero)
                    return false;
                components[ledger] = mass;
            }

            return components.Count > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Ячейки чертежа — минимум; больше того же вещества разрешено, чужие — нет.</summary>
    public static IReadOnlyList<string> ValidateMinimum(
        IReadOnlyDictionary<uint, UInt128> expected,
        IReadOnlyDictionary<uint, UInt128> actual)
    {
        var errors = new List<string>();
        if (expected.Keys.Concat(actual.Keys).Any(ledger =>
                !SubstanceComposition.IsSpendableMaterial(new LedgerId(ledger))))
        {
            errors.Add("Шлак нельзя использовать как материал, пока он не расщеплён.");
            return errors;
        }

        foreach (var (ledger, minMass) in expected.OrderBy(pair => pair.Key))
        {
            var have = actual.GetValueOrDefault(ledger);
            if (have < minMass)
            {
                errors.Add(
                    $"Не хватает вещества {SubstanceNames.GetName(new LedgerId(ledger))}: "
                    + $"нужно минимум {minMass}, есть {have}.");
            }
        }

        foreach (var ledger in actual.Keys.Where(ledger => !expected.ContainsKey(ledger)))
            errors.Add($"Вещества {ledger} нет в чертеже.");

        return errors;
    }

    public static UInt128 Total(IReadOnlyDictionary<uint, UInt128> components)
    {
        var total = UInt128.Zero;
        foreach (var mass in components.Values)
            total += mass;
        return total;
    }

    public static int ModifierPermille(int speed, int slow) =>
        Math.Max(0, 1000 + speed - slow);

    public static UInt128 ProgressStep(long rate, int speed, int slow) =>
        rate <= 0
            ? UInt128.Zero
            : (UInt128)rate * (UInt128)ModifierPermille(speed, slow) / (UInt128)1000;

    public static AccumulatorStep ProgressStepDt(
        long rate,
        int speed,
        int slow,
        long dtSeconds,
        long progressRemainder) =>
        IntegerRateAccumulator.Advance(
            ProgressStep(rate, speed, slow),
            dtSeconds,
            progressRemainder);

    public static bool ShouldAdvance(string tickUnit, long lastTickTurn, long turn) =>
        !string.Equals(tickUnit, "day", StringComparison.Ordinal)
        || lastTickTurn < 0
        || turn - lastTickTurn >= 24;

    public static IReadOnlyDictionary<uint, UInt128> ParseStored(
        IReadOnlyDictionary<string, string> stored)
    {
        var result = new Dictionary<uint, UInt128>();
        foreach (var (key, value) in stored)
        {
            if (uint.TryParse(key, out var ledger)
                && UInt128.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass)
                && mass > UInt128.Zero)
                result[ledger] = mass;
        }

        return result;
    }

    public static Dictionary<string, string> Format(
        IReadOnlyDictionary<uint, UInt128> components) =>
        components.ToDictionary(
            pair => pair.Key.ToString(CultureInfo.InvariantCulture),
            pair => pair.Value.ToString(CultureInfo.InvariantCulture),
            StringComparer.Ordinal);

    /// <summary>space: Ship, Base, Utility и Tank (контейнеры); ground: только Base.</summary>
    public static IReadOnlyList<string> AllowedCategories(string domain) =>
        string.Equals(domain, "ground", StringComparison.Ordinal)
            ? ["Base"]
            : ["Ship", "Base", "Utility", "Tank"];
}
