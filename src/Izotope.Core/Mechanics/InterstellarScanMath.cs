using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Целочисленная математика межзвёздного сканера: √-фокус луча (Вариант A),
/// масштабирование от полезной массы S и цена импульса ×2 от обычной.
/// Никаких float/double/decimal.
/// </summary>
public static class InterstellarScanMath
{
    public static long ComputeBeamRange(
        InterstellarScanSettings settings,
        int sectorWidthDeg) =>
        ComputeBeamRange(settings.BaseRange360, settings.MaxBeamRange, sectorWidthDeg);

    public static long ComputeBeamRange(
        long baseRange360,
        long maxBeamRange,
        int sectorWidthDeg)
    {
        if (baseRange360 <= 0 || maxBeamRange <= 0)
            return 0;

        var width = Math.Clamp(sectorWidthDeg, 1, 360);
        var ratioScaled = new UInt128(0, 360UL * 10_000UL) / (ulong)width;
        var focus = (long)IntegerMath.Sqrt(ratioScaled);
        Int128 raw = (Int128)baseRange360 * focus / 100;
        if (raw > maxBeamRange)
            return maxBeamRange;
        if (raw < 1)
            return 1;
        return (long)raw;
    }

    public static UInt128 ComputePulseCost(
        UInt128 regularEffectivePulseCost,
        int pulseCostMultiplier)
    {
        if (regularEffectivePulseCost == UInt128.Zero || pulseCostMultiplier <= 0)
            return UInt128.Zero;

        var multiplier = (UInt128)(uint)pulseCostMultiplier;
        if (regularEffectivePulseCost > UInt128.MaxValue / multiplier)
            return UInt128.MaxValue;
        return regularEffectivePulseCost * multiplier;
    }

    public static UInt128 ComputePulseCost(
        InterstellarScanSettings settings,
        UInt128 regularEffectivePulseCost) =>
        ComputePulseCost(regularEffectivePulseCost, settings.PulseCostMultiplier);

    public static long WaveSpeedPerHour(InterstellarScanSettings settings) =>
        settings.WaveSpeedPerHour;
}
