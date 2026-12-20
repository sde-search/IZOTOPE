using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Mechanics.Tank;

/// <summary>Команда перекачки Protium трюм ↔ бак. Issue #17.</summary>
internal static class TankPumpCommand
{
    public static async Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct)
    {
        var runtime = context.Runtime;
        if (!runtime.AllProperties.Any(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader),
                TankMechanic.KeyName,
                StringComparison.Ordinal)))
            throw new MechanicCommandException("У сущности нет свойства tank.");

        var direction = Field(context, "direction");
        if (direction is not (FuelTankPump.ToTank or FuelTankPump.ToCargo))
            throw new MechanicCommandException("direction: ожидается to_tank или to_cargo.");

        if (!UInt128.TryParse(Field(context, "amount"), out var amount) || amount == UInt128.Zero)
            throw new MechanicCommandException("amount: нужно положительное целое.");

        var entityId = checked((long)runtime.EntityId.Value);
        var entity = await runtime.World.GetEntityAsync(entityId, ct);
        var stateJson = entity?.State ?? "{}";
        var balances = await runtime.World.GetBalancesAsync(entityId, ct);

        var installed = new Dictionary<LedgerId, UInt128>();
        var hull = UInt128.Zero;
        foreach (var cell in runtime.AllCells)
        {
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
            hull += cell.Mass;
        }

        var tankCapacity = TankCapacity.Resolve(
            runtime.AllProperties, hull, runtime.Randomizer, runtime.Seed).Capacity;
        var cargoCapacity = CargoCapacity.Resolve(
            runtime.AllProperties, hull, runtime.Randomizer, runtime.Seed).Capacity;
        // Issue #19: fill включает установленную ячейку 101; качаем свободный остаток сверх fill ↔ бак.
        var balanceProtium = balances.GetValueOrDefault(SubstanceLedgers.Protium);
        var installedProtium = installed.GetValueOrDefault(SubstanceLedgers.Protium);
        var fill = FuelTankFill.Reserve(stateJson, balances, installed, tankCapacity);
        var cargoProtium = FuelTankFill.CargoProtium(balanceProtium, fill);
        var freeTankReserve = FuelTankFill.FreeTankReserve(fill, installedProtium);
        var cargoUsed = CargoLedger.FreeCargoMass(balances, installed, freeTankReserve);

        if (!FuelTankPump.TryApply(
                direction, amount, fill, cargoProtium, tankCapacity, cargoUsed, cargoCapacity,
                out var nextFill, out var error))
            throw new MechanicCommandException(error);

        return [new SetStateEffect(runtime.EntityId, FuelTankFill.StateKey, new FuelTankFill(nextFill).ToJson())];
    }

    private static string Field(MechanicCommandContext context, string name) =>
        context.Fields.TryGetValue(name, out var value) ? value.Trim() : "";
}
