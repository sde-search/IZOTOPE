using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Делит балансы сущности на корпус, топливо бака и трюм.
/// Сумма трёх частей равна сумме балансов.
/// </summary>
public static class CargoBook
{
    public static IReadOnlyList<CargoStack> Stacks(
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<LedgerId, UInt128> installed,
        UInt128 fuelProtium)
    {
        var stacks = new List<CargoStack>();
        foreach (var (ledger, balance) in balances.OrderBy(p => p.Key.Value))
        {
            var locked = installed.GetValueOrDefault(ledger);
            var free = balance > locked ? balance - locked : UInt128.Zero;
            if (ledger == SubstanceLedgers.Protium)
            {
                // Issue #19: fill включает установленную ячейку 101; из свободного остатка занимает только часть сверх неё.
                var fuelAboveLocked = fuelProtium > locked ? fuelProtium - locked : UInt128.Zero;
                var fuel = free < fuelAboveLocked ? free : fuelAboveLocked;
                free -= fuel;
            }

            if (free > UInt128.Zero)
                stacks.Add(new CargoStack(ledger, free));
        }

        return stacks;
    }

    public static UInt128 Used(IReadOnlyList<CargoStack> stacks)
    {
        var used = UInt128.Zero;
        foreach (var stack in stacks)
            used += stack.Amount;
        return used;
    }
}
