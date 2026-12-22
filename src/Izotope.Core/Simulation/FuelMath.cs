namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленные расчёты топлива от <see cref="FuelSettings"/>: сгорание в полёте,
/// сбор на стоянке и цена импульса. Остатки деления уходят в энтропию.
/// Без float/double/decimal.
/// </summary>
public static class FuelMath
{
    /// <summary>Расход без учёта массы (mass_mode = off).</summary>
    public static FuelBurnPlan ComputeFlightBurn(
        FuelSettings settings,
        string antennaMode,
        IEnumerable<IFuelConsumptionModifier>? modifiers = null) =>
        ComputeFlightBurn(settings, antennaMode, modifiers, UInt128.Zero, UInt128.Zero, UInt128.Zero);

    /// <summary>
    /// Расход за 1 час полёта с учётом массы, груза, надбавки за приём (‰)
    /// и подключаемых модификаторов. Инвариант: FuelToBurn = SlagProduced,
    /// остаток деления — в энтропию.
    /// </summary>
    public static FuelBurnPlan ComputeFlightBurn(
        FuelSettings settings,
        string antennaMode,
        IEnumerable<IFuelConsumptionModifier>? modifiers,
        UInt128 mass,
        UInt128 totalMass,
        UInt128 cargoMass)
    {
        UInt128 baseBurn = new(0, settings.BurnPerHour);
        UInt128 extra = UInt128.Zero;
        UInt128 entropyRem = UInt128.Zero;

        if (settings.MassMode != FuelSettings.OffMassMode)
        {
            var massFactor = MassFactorPermille(mass, settings.ReferenceMass, settings.Curve);
            var cargoPermille = totalMass == UInt128.Zero
                ? UInt128.Zero
                : cargoMass * (UInt128)settings.CargoPenaltyPermille / totalMass;
            var scaled = baseBurn * (massFactor + cargoPermille);
            baseBurn = scaled / 1_000;
            entropyRem += scaled % 1_000;
        }

        if (antennaMode is "receive" or "radar-passive" or "radar-active")
        {
            var scaled = baseBurn * settings.ReceivePenaltyPermille;
            extra += scaled / 1_000;
            entropyRem += scaled % 1_000;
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
    /// Множитель расхода от массы в промилле (1000 — нейтрально).
    /// ratio — линейно от массы, amount — фиксированное количество, sqrt — корень.
    /// </summary>
    public static UInt128 MassFactorPermille(UInt128 mass, ulong referenceMass, string curve)
    {
        if (mass == UInt128.Zero || referenceMass == 0)
            return new UInt128(0, 1_000);

        var reference = new UInt128(0, referenceMass);
        return curve switch
        {
            "amount" => new UInt128(0, 1_000),
            "sqrt" => IntegerMath.Sqrt(mass * reference) * 1_000 / reference,
            _ => mass * 1_000 / reference,
        };
    }

    /// <summary>Расход за dtSeconds с накопителем суб-квантового остатка (rate — квант/ч).</summary>
    public static AccumulatorStep ComputeFlightBurnDt(
        FuelSettings settings,
        string antennaMode,
        IEnumerable<IFuelConsumptionModifier>? modifiers,
        UInt128 mass,
        UInt128 totalMass,
        UInt128 cargoMass,
        long dtSeconds,
        long burnRemainder) =>
        IntegerRateAccumulator.Advance(
            ComputeFlightBurn(settings, antennaMode, modifiers, mass, totalMass, cargoMass).FuelToBurn,
            dtSeconds,
            burnRemainder);

    /// <summary>Базовая ставка сбора на стоянке (4200/ч silence, 500/ч активная антенна) до расстояния.</summary>
    public static UInt128 IdleHarvestBasePerHour(FuelSettings settings, string antennaMode) =>
        string.Equals(antennaMode, "silence", StringComparison.Ordinal)
            ? new UInt128(0, settings.HarvestSilence)
            : new UInt128(0, settings.HarvestActive);

    /// <summary>
    /// Множитель расстояния до ближайшей звезды в промилле: 1000‰ до 20 000 ед.,
    /// далее обратный квадрат с минимумом 50‰ (глубокий войд).
    /// </summary>
    public static int HarvestDistanceFactorPermille(UInt128 distanceSquared)
    {
        var full = (ulong)FuelPhysics.HarvestFullRateDistance;
        var fullSq = (UInt128)full * full;
        if (distanceSquared <= fullSq)
            return 1_000;

        var scaled = fullSq * 1_000 / distanceSquared;
        if (scaled < (UInt128)FuelPhysics.HarvestMinFactorPermille)
            return FuelPhysics.HarvestMinFactorPermille;
        return (int)scaled;
    }

    /// <summary>Эффективная ставка сбора в час с учётом расстояния до звезды.</summary>
    public static UInt128 IdleHarvestRatePerHour(
        FuelSettings settings,
        string antennaMode,
        UInt128 distanceSquared)
    {
        var baseRate = IdleHarvestBasePerHour(settings, antennaMode);
        var factor = (UInt128)HarvestDistanceFactorPermille(distanceSquared);
        return baseRate * factor / 1_000;
    }

    /// <summary>Сбор за dtSeconds с накопителем остатка, ограничением бака и расстоянием до звезды.</summary>
    public static AccumulatorStep ComputeIdleHarvestDt(
        FuelSettings settings,
        UInt128 currentFuel,
        UInt128 tankCapacity,
        string antennaMode,
        UInt128 distanceSquared,
        long dtSeconds,
        long harvestRemainder)
    {
        var rate = IdleHarvestRatePerHour(settings, antennaMode, distanceSquared);
        var step = IntegerRateAccumulator.Advance(rate, dtSeconds, harvestRemainder);
        var free = currentFuel >= tankCapacity ? UInt128.Zero : tankCapacity - currentFuel;
        var whole = step.WholeDelta <= free ? step.WholeDelta : free;
        return new AccumulatorStep(whole, step.NewRemainder);
    }

    /// <summary>Сколько топлива собирается за час стоянки с учётом потолка бака и расстояния до звезды.</summary>
    public static UInt128 ComputeIdleHarvest(
        FuelSettings settings,
        UInt128 currentFuel,
        UInt128 tankCapacity,
        string antennaMode,
        UInt128 distanceSquared)
    {
        if (currentFuel >= tankCapacity)
            return UInt128.Zero;

        var rate = IdleHarvestRatePerHour(settings, antennaMode, distanceSquared);
        var freeSpace = tankCapacity - currentFuel;
        return rate <= freeSpace ? rate : freeSpace;
    }

    /// <summary>Цена одного импульса/сообщения в квантах.</summary>
    public static UInt128 PulseCost(FuelSettings settings) => new(0, settings.PulseCost);

    /// <summary>Радиус сбора: 0 — без ограничения, иначе расстояние² ≤ радиус².</summary>
    public static bool WithinHarvestRadius(FuelSettings settings, long distanceSquared)
    {
        if (settings.HarvestRadius <= 0)
            return true;

        Int128 limit = (Int128)settings.HarvestRadius * settings.HarvestRadius;
        return (Int128)distanceSquared <= limit;
    }
}
