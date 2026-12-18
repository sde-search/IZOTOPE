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
        var installed = new Dictionary<LedgerId, UInt128>();
        var hull = UInt128.Zero;
        foreach (var cell in cells)
        {
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
            hull += cell.Mass;
        }

        IReadOnlyList<CargoStack> stacks;
        if (IsShip(templateName))
        {
            var tank = TankCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
            var protium = balances.GetValueOrDefault(SubstanceLedgers.Protium);
            var fuel = protium < tank ? protium : tank;
            stacks = CargoBook.Stacks(balances, installed, fuel);
        }
        else
        {
            stacks = CargoBook.Stacks(balances, installed, UInt128.Zero);
        }

        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var stack in stacks)
            result[stack.Ledger] = stack.Amount;
        return result;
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
        if (IsShip(templateName))
        {
            var hull = UInt128.Zero;
            foreach (var cell in cells)
                hull += cell.Mass;
            var tank = TankCapacity.Resolve(properties, hull, randomizer, seed).Capacity;
            var substance = new LedgerId(fuelSubstance);
            var available = balances.GetValueOrDefault(substance);
            return available < tank ? available : tank;
        }

        return FreeCargo(templateName, properties, balances, cells, randomizer, seed)
            .GetValueOrDefault(new LedgerId(fuelSubstance));
    }

    public static bool HasProperty(IReadOnlyList<GameProperty> properties, string reader)
    {
        var key = PropertyRules.NormalizeKey(reader);
        return properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            key,
            StringComparison.Ordinal));
    }
}
