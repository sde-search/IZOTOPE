using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>Расчёт свободного места в трюме для шага mine (только Core-функции).</summary>
internal static class AiCargo
{
    public readonly record struct Space(
        bool HasCargo,
        UInt128 Capacity,
        UInt128 Used,
        UInt128 Free);

    public static bool HasCargo(IReadOnlyList<GameProperty> properties) =>
        properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            CargoCapacity.Key,
            StringComparison.Ordinal));

    public static async Task<Space> ResolveAsync(
        IWorldView world,
        WorldEntityRecord entity,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyList<MaterialFill> cells,
        UInt128 totalMass,
        IRandomizer randomizer,
        ulong seed,
        CancellationToken ct)
    {
        if (!HasCargo(properties))
            return new Space(false, UInt128.Zero, UInt128.Zero, UInt128.Zero);

        var capacity = CargoCapacity.Resolve(properties, totalMass, randomizer, seed).Capacity;
        var installed = Installed(cells);
        var balances = await world.GetBalancesAsync(entity.Id, ct);
        var reserve = UInt128.Zero;
        if (IsShip(entity.TemplateName))
        {
            var tank = TankCapacity.Resolve(properties, totalMass, randomizer, seed).Capacity;
            // Issue #19: AiCargo резервирует бак из fill; в FreeCargoMass идёт только часть сверх установленной ячейки 101.
            reserve = FuelTankFill.Reserve(entity.State, balances, installed, tank);
        }

        var freeTankReserve = FuelTankFill.FreeTankReserve(
            reserve, installed.GetValueOrDefault(SubstanceLedgers.Protium));
        var used = CargoLedger.FreeCargoMass(balances, installed, freeTankReserve);
        var free = capacity > used ? capacity - used : UInt128.Zero;
        return new Space(true, capacity, used, free);
    }

    private static bool IsShip(string templateName) =>
        string.Equals(templateName, EntityTemplates.PlayerShip, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.Ship, StringComparison.Ordinal);

    private static Dictionary<LedgerId, UInt128> Installed(IReadOnlyList<MaterialFill> cells)
    {
        var installed = new Dictionary<LedgerId, UInt128>();
        foreach (var cell in cells)
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
        return installed;
    }
}
