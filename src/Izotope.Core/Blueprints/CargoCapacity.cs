using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Ёмкость трюма: свойство `cargo.capacity` важнее расчёта по корпусу.
/// Несколько свойств — берётся максимум; без свойства — прежняя ёмкость корпуса.
/// </summary>
public static class CargoCapacity
{
    public const string Key = "cargo";
    public const long DefaultCapacity = 1000;

    public readonly record struct Result(UInt128 Capacity, string Source);

    public static Result Resolve(
        IReadOnlyList<GameProperty> properties,
        UInt128 hullCapacity)
    {
        var found = false;
        var best = UInt128.Zero;
        foreach (var property in properties)
        {
            if (!string.Equals(
                    PropertyRules.NormalizeKey(property.Reader),
                    Key,
                    StringComparison.Ordinal))
                continue;

            found = true;
            var capacity = CapacityOf(property);
            if (capacity > best)
                best = capacity;
        }

        return found
            ? new Result(best, "property")
            : new Result(hullCapacity, "hull");
    }

    public static UInt128 CapacityOf(GameProperty property) =>
        CapacityFromParameters(property.Parameters);

    public static UInt128 CapacityFromParameters(
        IReadOnlyDictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue("capacity", out var raw)
            || string.IsNullOrWhiteSpace(raw))
            return (UInt128)DefaultCapacity;

        return UInt128.TryParse(raw.Trim(), out var parsed)
            ? parsed
            : (UInt128)DefaultCapacity;
    }
}
