using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Свободный трюм и доступное топливо станции для механики производства.</summary>
internal static class CraftCargo
{
    public static bool IsShip(string templateName) =>
        string.Equals(templateName, EntityTemplates.PlayerShip, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.Ship, StringComparison.Ordinal);

    /// <summary>
    /// Свободные остатки веществ (баланс минус установленные ячейки) для траты в производстве.
    /// Протий не резервируется здесь: его топливный остаток учитывается только в <see cref="FreeSpace"/>,
    /// а списать свободный протий как материал чертежа можно.
    /// </summary>
    public static IReadOnlyDictionary<LedgerId, UInt128> FreeCargo(
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyList<MaterialFill> cells)
    {
        var installed = Installed(cells, out _);
        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var (ledger, balance) in balances)
        {
            var free = CargoLedger.Free(balance, installed.GetValueOrDefault(ledger));
            if (free > UInt128.Zero)
                result[ledger] = free;
        }

        return result;
    }

    /// <summary>Свободный объём трюма (ёмкость минус занятый свободный груз).</summary>
    public static UInt128 FreeSpace(
        string templateName,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyList<MaterialFill> cells,
        IRandomizer randomizer,
        ulong seed,
        string? entityState = null)
    {
        var installed = Installed(cells, out var hull);
        var reserved = ReservedProtium(
            templateName, properties, balances, installed, hull, randomizer, seed, entityState);
        var freeTankReserve = FuelTankFill.FreeTankReserve(
            reserved, installed.GetValueOrDefault(SubstanceLedgers.Protium));
        var used = CargoLedger.FreeCargoMass(balances, installed, freeTankReserve);
        var capacity = CargoCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
        return capacity > used ? capacity - used : UInt128.Zero;
    }

    public static UInt128 FuelAvailable(
        string templateName,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyList<MaterialFill> cells,
        uint fuelSubstance,
        string? entityState = null,
        UInt128 tankCapacity = default)
    {
        var substance = new LedgerId(fuelSubstance);
        if (IsShip(templateName) && substance == SubstanceLedgers.Protium)
        {
            var installed = Installed(cells, out _);
            // Issue #19: доступное топливо корабля = fill (включая установленную ячейку 101).
            return FuelTankFill.Reserve(entityState, balances, installed, tankCapacity);
        }

        if (IsShip(templateName))
            return balances.GetValueOrDefault(substance);

        return FreeCargo(balances, cells).GetValueOrDefault(substance);
    }

    public static bool HasProperty(IReadOnlyList<GameProperty> properties, string reader)
    {
        var key = PropertyRules.NormalizeKey(reader);
        return properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            key,
            StringComparison.Ordinal));
    }

    private static Dictionary<LedgerId, UInt128> Installed(
        IReadOnlyList<MaterialFill> cells,
        out UInt128 hull)
    {
        var installed = new Dictionary<LedgerId, UInt128>();
        hull = UInt128.Zero;
        foreach (var cell in cells)
        {
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
            hull += cell.Mass;
        }

        return installed;
    }

    private static UInt128 ReservedProtium(
        string templateName,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<LedgerId, UInt128> installed,
        UInt128 hull,
        IRandomizer randomizer,
        ulong seed,
        string? entityState)
    {
        if (!IsShip(templateName))
            return UInt128.Zero;

        var tank = TankCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
        // Issue #19: резерв протия для трюма — часть fill сверх установленной ячейки 101.
        return FuelTankFill.Reserve(entityState, balances, installed, tank);
    }
}
