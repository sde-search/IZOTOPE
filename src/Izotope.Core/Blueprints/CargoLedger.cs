using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Разделяет балансы сущности на занятое ячейками/баком и свободный груз.
/// Все расчёты целочисленные, переполнение насыщает UInt128.MaxValue.
/// </summary>
public static class CargoLedger
{
    public static UInt128 Free(UInt128 balance, UInt128 installed) =>
        balance > installed ? balance - installed : UInt128.Zero;

    // Issue #19: ShipFuelReserve — минимум доступного протия и ёмкости; fill считается в FuelTankFill.
    public static UInt128 ShipFuelReserve(UInt128 freeProtium, UInt128 tankCapacity) =>
        freeProtium < tankCapacity ? freeProtium : tankCapacity;

    public static UInt128 FreeCargoMass(
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<LedgerId, UInt128> installed,
        UInt128 reservedProtium)
    {
        var total = UInt128.Zero;
        foreach (var (ledger, balance) in balances)
        {
            var free = Free(balance, installed.GetValueOrDefault(ledger));
            if (ledger == SubstanceLedgers.Protium)
                free = free > reservedProtium ? free - reservedProtium : UInt128.Zero;

            total = SaturatingAdd(total, free);
        }

        return total;
    }

    public static bool Fits(UInt128 freeCargoMass, UInt128 incoming) =>
        incoming <= freeCargoMass;

    private static UInt128 SaturatingAdd(UInt128 left, UInt128 right) =>
        right > UInt128.MaxValue - left ? UInt128.MaxValue : left + right;
}
