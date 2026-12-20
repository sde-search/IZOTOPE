using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Определяет назначение добычи: свой трюм (cargo) или счёт основного корабля владельца.</summary>
internal static class MiningDestinationResolver
{
    public static async Task<MiningDestination> ResolveAsync(
        IWorldView world,
        WorldEntityRecord miner,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyList<MaterialFill> cells,
        UInt128 totalMass,
        IRandomizer randomizer,
        ulong seed,
        CancellationToken ct)
    {
        if (HasCargo(properties))
        {
            var capacity = CargoCapacity.Resolve(
                properties, totalMass, randomizer, seed).Capacity;
            var installed = Installed(cells);
            var balances = await world.GetBalancesAsync(miner.Id, ct);
            var reserve = UInt128.Zero;
            if (MiningMath.IsPlayerShip(miner.TemplateName))
            {
                var tank = TankCapacity.Resolve(
                    properties, totalMass, randomizer, seed).Capacity;
                // Issue #19: резерв бака для добычи — fill; в FreeCargoMass идёт только часть сверх установленной ячейки 101.
                reserve = FuelTankFill.Reserve(miner.State, balances, installed, tank);
            }

            var freeTankReserve = FuelTankFill.FreeTankReserve(
                reserve, installed.GetValueOrDefault(SubstanceLedgers.Protium));
            var used = CargoLedger.FreeCargoMass(balances, installed, freeTankReserve);
            var free = capacity > used ? capacity - used : UInt128.Zero;
            return new MiningDestination(
                MiningDestination.OwnCargo, miner.Id, true, capacity, used, free);
        }

        if (miner.ControllerPlayerId is not long controller)
            return MiningDestination.None;

        var shipId = await world.FindPlayerShipIdAsync(controller, ct);
        return shipId is > 0
            ? new MiningDestination(
                MiningDestination.OwnerShipAccount,
                shipId.Value,
                false,
                UInt128.Zero,
                UInt128.Zero,
                UInt128.Zero)
            : MiningDestination.None;
    }

    public static bool HasCargo(IReadOnlyList<GameProperty> properties) =>
        properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            CargoCapacity.Key,
            StringComparison.Ordinal));

    private static Dictionary<LedgerId, UInt128> Installed(IReadOnlyList<MaterialFill> cells)
    {
        var installed = new Dictionary<LedgerId, UInt128>();
        foreach (var cell in cells)
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
        return installed;
    }
}
