namespace Izotope.Core.Simulation;

/// <summary>
/// Чистая целочисленная физика топливной системы (Protium 101 ↔ Slag 216, сбор от звёзд).
/// Без float/double/decimal.
/// </summary>
public static class FuelPhysics
{
    public const ulong DefaultTankCapacity = 10_000;
    public const ulong BaseFlightBurnPerHour = 410;          // ~24 ч полёта на полном баке (9 840 квантов)
    public const ulong IdleHarvestSilencePerHour = 4_200;      // ×5 к базовым 840: полный бак 50 000 у звезды за ~12 ч
    public const ulong IdleHarvestActiveAntennaPerHour = 500;  // ×5 к базовым 100: медленный сбор при активной антенне
    public const ulong BasePulseFuelCost = 100;
    public const long HarvestFullRateDistance = 20_000;        // до 20 000 ед. от звезды множитель 1000‰
    public const int HarvestMinFactorPermille = 50;             // минимум 50‰ (5%) в глубоком войде

    /// <summary>
    /// Одновременный приём + передача (radar-active) запрещён в полёте.
    /// В полёте можно включить только один из режимов: silence, receive или transmit.
    /// </summary>
    public static bool IsDuplexMode(string antennaMode) =>
        string.Equals(antennaMode, "radar-active", StringComparison.Ordinal);

    /// <summary>
    /// Считает расход топлива за 1 час полёта с учётом +3% за режим приёма
    /// и подключаемых модификаторов IFuelConsumptionModifier.
    /// </summary>
    public static FuelBurnPlan ComputeFlightBurn(
        string antennaMode,
        IEnumerable<IFuelConsumptionModifier>? modifiers = null)
    {
        UInt128 baseBurn = new(0, BaseFlightBurnPerHour);
        UInt128 extra = UInt128.Zero;
        UInt128 entropyRem = UInt128.Zero;

        if (antennaMode is "receive" or "radar-passive" or "radar-active")
        {
            var (recvExtra, rem) = ScannerPhysics.ComputeReceiveFuelOverhead(baseBurn);
            extra += recvExtra;
            entropyRem += rem;
        }

        if (modifiers != null)
        {
            long deltaPermille = 0;
            foreach (var mod in modifiers)
                deltaPermille += mod.GetDeltaPermille(antennaMode);

            if (deltaPermille != 0)
            {
                var absDelta = (ulong)(deltaPermille < 0 ? -deltaPermille : deltaPermille);
                var totalBeforeMod = baseBurn + extra;
                var modScaled = totalBeforeMod * absDelta;
                var modAmount = modScaled / 1_000;
                entropyRem += modScaled % 1_000;

                if (deltaPermille > 0)
                    extra += modAmount;
                else if (modAmount >= totalBeforeMod)
                    baseBurn = UInt128.One;
                else
                    baseBurn = totalBeforeMod - modAmount;
            }
        }

        var totalBurn = baseBurn + extra;
        return new FuelBurnPlan(
            FuelToBurn: totalBurn,
            SlagProduced: totalBurn,
            EntropyRemainder: entropyRem);
    }

    /// <summary>
    /// Считает, сколько квантов Protium корабль соберёт за 1 час стоянки (в дрейфе).
    /// </summary>
    public static UInt128 ComputeIdleHarvest(UInt128 currentFuel, UInt128 tankCapacity, string antennaMode)
    {
        if (currentFuel >= tankCapacity)
            return UInt128.Zero;

        var rate = string.Equals(antennaMode, "silence", StringComparison.Ordinal)
            ? new UInt128(0, IdleHarvestSilencePerHour)
            : new UInt128(0, IdleHarvestActiveAntennaPerHour);

        var freeSpace = tankCapacity - currentFuel;
        return rate <= freeSpace ? rate : freeSpace;
    }
}
