using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Проверка согласованности чертежа: топливо из ячеек (fuel.burn_substance)
/// не должно превышать ёмкость бака (tank.capacity через TankCapacity.Resolve).
/// Все числа берутся из свойств и состава, в коде только сравнение.
/// </summary>
public static class FuelCapacityRules
{
    public static IReadOnlyList<string> Validate(
        IReadOnlyDictionary<LedgerId, UInt128> materials,
        IReadOnlyList<GameProperty> properties,
        UInt128 hullTankCapacity,
        ulong seed = 0)
    {
        var errors = new List<string>();
        var hasFuel = properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            FuelSettings.Key,
            StringComparison.Ordinal));
        if (!hasFuel)
            return errors;

        var settings = FuelSettings.Resolve(properties, Randomizer.Default, seed);
        var fuelLedger = new LedgerId(settings.BurnSubstance);
        var fuelAmount = materials.GetValueOrDefault(fuelLedger, UInt128.Zero);
        if (fuelAmount == UInt128.Zero)
        {
            errors.Add(
                $"В чертеже нет топлива: {SubstanceNames.GetName(fuelLedger)} (LedgerId {fuelLedger.Value}).");
            return errors;
        }

        var tank = TankCapacity.Resolve(properties, hullTankCapacity, Randomizer.Default, seed);
        if (fuelAmount <= tank.Capacity)
            return errors;

        errors.Add(
            $"Топливо в чертеже: {fuelAmount}, ёмкость бака: {tank.Capacity} — " +
            "уменьшите ячейку топлива или увеличьте capacity.");
        return errors;
    }
}
