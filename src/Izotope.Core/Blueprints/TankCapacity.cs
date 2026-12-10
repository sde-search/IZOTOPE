using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>Ёмкость топливного бака: свойство `tank.capacity` важнее корпуса.</summary>
public static class TankCapacity
{
    public const string Key = "tank";
    public const long DefaultCapacity = (long)FuelPhysics.DefaultTankCapacity;

    public readonly record struct Result(UInt128 Capacity, string Source);

    public static Result Resolve(
        IReadOnlyList<GameProperty> properties,
        UInt128 hullCapacity,
        IRandomizer? randomizer = null,
        ulong seed = 0)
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
            var capacity = CapacityOf(property, randomizer, seed);
            if (capacity > best)
                best = capacity;
        }

        return found
            ? new Result(best, "property")
            : new Result(hullCapacity, "hull");
    }

    public static UInt128 CapacityOf(
        GameProperty property,
        IRandomizer? randomizer = null,
        ulong seed = 0) =>
        CapacityFromParameters(property.Parameters, randomizer, seed);

    public static UInt128 CapacityFromParameters(
        IReadOnlyDictionary<string, string> parameters,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        if (!parameters.TryGetValue("capacity", out var raw)
            || string.IsNullOrWhiteSpace(raw))
            return (UInt128)DefaultCapacity;

        var value = RandomParameter.ResolveNumber(
            raw, randomizer ?? Randomizer.Default, seed, DefaultCapacity);
        return value >= 0 ? (UInt128)value : (UInt128)DefaultCapacity;
    }
}
