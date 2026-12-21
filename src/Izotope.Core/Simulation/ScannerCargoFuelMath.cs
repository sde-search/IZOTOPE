using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Simulation;

/// <summary>
/// Доступный сканеру Protium 101 строго из трюма (Issue #71).
/// Со свойством `tank` бак считается через <see cref="FuelTankFill.Resolve"/>,
/// без свойства `tank` корпусная ёмкость баком не считается: fill = 0,
/// доступен только свободный остаток сверх установленных ячеек 101.
/// </summary>
public static class ScannerCargoFuelMath
{
    public readonly record struct Result(
        bool HasCargo,
        bool HasTank,
        UInt128 Fill,
        UInt128 CargoProtium);

    public static Result Resolve(
        IReadOnlyList<GameProperty> properties,
        string? entityState,
        UInt128 balanceProtium,
        UInt128 installedProtium,
        UInt128 hullTankCapacity,
        IRandomizer? randomizer = null,
        ulong seed = 0)
    {
        ArgumentNullException.ThrowIfNull(properties);

        var hasCargo = HasReader(properties, CargoCapacity.Key);
        var hasTank = HasReader(properties, TankCapacity.Key);
        if (hasTank)
        {
            var tankCapacity = TankCapacity.Resolve(
                properties, hullTankCapacity, randomizer, seed).Capacity;
            var fill = FuelTankFill.Resolve(
                entityState, balanceProtium, installedProtium, tankCapacity);
            var cargoProtium = hasCargo
                ? UInt128.Min(
                    FuelTankFill.CargoProtium(balanceProtium, fill),
                    CargoLedger.Free(balanceProtium, installedProtium))
                : UInt128.Zero;
            return new Result(hasCargo, true, fill, cargoProtium);
        }

        // Без свойства tank корпусная ёмкость не используется как бак.
        var available = hasCargo
            ? CargoLedger.Free(balanceProtium, installedProtium)
            : UInt128.Zero;
        return new Result(hasCargo, false, UInt128.Zero, available);
    }

    private static bool HasReader(IReadOnlyList<GameProperty> properties, string key)
    {
        foreach (var property in properties)
        {
            if (string.Equals(
                    PropertyRules.NormalizeKey(property.Reader),
                    key,
                    StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
