using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>Чистый расчёт состава чертежа по ячейкам и проверки годности веществ.</summary>
public static class BlueprintRecipeMath
{
    public static IReadOnlyDictionary<LedgerId, UInt128> RequiredComponents(IReadOnlyList<BlueprintCellRef> cells)
    {
        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var cell in cells)
        {
            if (cell.Mass == UInt128.Zero)
                continue;
            result.TryGetValue(cell.LedgerId, out var mass);
            result[cell.LedgerId] = SaturatingAdd(mass, cell.Mass);
        }

        return result;
    }

    public static IReadOnlyList<string> ValidateSpendable(IEnumerable<LedgerId> ledgers)
    {
        var errors = new List<string>();
        var seen = new HashSet<LedgerId>();
        foreach (var ledger in ledgers)
        {
            if (!seen.Add(ledger))
                continue;
            if (!SubstanceComposition.IsSpendableMaterial(ledger))
            {
                errors.Add(
                    $"Вещество {SubstanceNames.GetName(ledger)}: "
                    + "шлак нельзя использовать как материал, пока он не расщеплён.");
            }
        }

        return errors;
    }

    public static UInt128 TotalMass(IReadOnlyDictionary<LedgerId, UInt128> components)
    {
        var total = UInt128.Zero;
        foreach (var mass in components.Values)
            total = SaturatingAdd(total, mass);
        return total;
    }

    public static IReadOnlyList<string> ValidateExact(
        IReadOnlyDictionary<LedgerId, UInt128> expected,
        IReadOnlyDictionary<LedgerId, UInt128> actual)
    {
        var errors = new List<string>();
        foreach (var ledger in expected.Keys.Concat(actual.Keys).Distinct().OrderBy(id => id.Value))
        {
            var need = expected.GetValueOrDefault(ledger);
            var have = actual.GetValueOrDefault(ledger);
            if (have == need)
                continue;

            var name = SubstanceNames.GetName(ledger);
            if (have < need)
                errors.Add($"Не хватает вещества {name}: нужно {need}, есть {have}.");
            else if (need == UInt128.Zero)
                errors.Add($"Вещества {name} нет в чертеже.");
            else
                errors.Add($"Вещества {name}: нужно ровно {need}, есть {have}.");
        }

        return errors;
    }

    private static UInt128 SaturatingAdd(UInt128 left, UInt128 right) =>
        right > UInt128.MaxValue - left ? UInt128.MaxValue : left + right;
}
