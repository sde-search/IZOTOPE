using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Свободный трюм и доступное топливо станции для механики производства.</summary>
internal static class CraftCargo
{
    public static bool IsShip(string templateName) =>
        string.Equals(templateName, EntityTemplates.PlayerShip, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.Ship, StringComparison.Ordinal);

    public static IReadOnlyDictionary<LedgerId, UInt128> FreeCargo(
        string templateName,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyList<MaterialFill> cells,
        IRandomizer randomizer,
        ulong seed)
    {
        var installed = Installed(cells, out var hull);
        var reserved = ReservedProtium(templateName, properties, balances, installed, hull, randomizer, seed);

        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var (ledger, balance) in balances)
        {
            var free = CargoLedger.Free(balance, installed.GetValueOrDefault(ledger));
            if (ledger == SubstanceLedgers.Protium && reserved > UInt128.Zero)
                free = free > reserved ? free - reserved : UInt128.Zero;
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
        ulong seed)
    {
        var installed = Installed(cells, out var hull);
        var reserved = ReservedProtium(templateName, properties, balances, installed, hull, randomizer, seed);
        var used = CargoLedger.FreeCargoMass(balances, installed, reserved);
        var capacity = CargoCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
        return capacity > used ? capacity - used : UInt128.Zero;
    }

    public static UInt128 FuelAvailable(
        string templateName,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyList<MaterialFill> cells,
        uint fuelSubstance,
        IRandomizer randomizer,
        ulong seed)
    {
        var substance = new LedgerId(fuelSubstance);
        if (IsShip(templateName))
        {
            var installed = Installed(cells, out var hull);
            var free = CargoLedger.Free(
                balances.GetValueOrDefault(substance),
                installed.GetValueOrDefault(substance));
            if (substance == SubstanceLedgers.Protium)
            {
                var tank = TankCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
                return CargoLedger.ShipFuelReserve(free, tank);
            }

            return free;
        }

        return FreeCargo(templateName, properties, balances, cells, randomizer, seed)
            .GetValueOrDefault(substance);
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
        ulong seed)
    {
        if (!IsShip(templateName))
            return UInt128.Zero;

        var freeProtium = CargoLedger.Free(
            balances.GetValueOrDefault(SubstanceLedgers.Protium),
            installed.GetValueOrDefault(SubstanceLedgers.Protium));
        var tank = TankCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
        return CargoLedger.ShipFuelReserve(freeProtium, tank);
    }
}
