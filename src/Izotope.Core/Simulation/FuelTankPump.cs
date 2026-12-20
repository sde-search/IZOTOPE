namespace Izotope.Core.Simulation;

/// <summary>
/// Перекачка Protium между виртуальным баком и трюмом. Счёт леджера не меняется.
/// </summary>
public static class FuelTankPump
{
    public const string ToTank = "to_tank";
    public const string ToCargo = "to_cargo";

    // Issue #19: перекачка работает только между свободным трюмом и fill; установленная ячейка 101 недоступна.
    public static bool TryApply(
        string action,
        UInt128 amount,
        UInt128 fill,
        UInt128 cargoProtium,
        UInt128 tankCapacity,
        UInt128 cargoUsed,
        UInt128 cargoCapacity,
        out UInt128 nextFill,
        out string error)
    {
        nextFill = fill;
        error = "";
        if (amount == UInt128.Zero)
        {
            error = "amount: нужно положительное целое.";
            return false;
        }

        if (action == ToTank)
        {
            if (cargoProtium < amount)
            {
                error = $"В трюме Protium: {cargoProtium}, нужно {amount}.";
                return false;
            }

            if (fill > tankCapacity || amount > tankCapacity - fill)
            {
                error = $"Бак переполнится: fill {fill}, ёмкость {tankCapacity}.";
                return false;
            }

            nextFill = fill + amount;
            return true;
        }

        if (action == ToCargo)
        {
            if (fill < amount)
            {
                error = $"В баке: {fill}, нужно {amount}.";
                return false;
            }

            if (cargoUsed > cargoCapacity || amount > cargoCapacity - cargoUsed)
            {
                error = $"Трюм не вместит: занято {cargoUsed}, ёмкость {cargoCapacity}.";
                return false;
            }

            nextFill = fill - amount;
            return true;
        }

        error = "action: ожидается to_tank или to_cargo.";
        return false;
    }
}
