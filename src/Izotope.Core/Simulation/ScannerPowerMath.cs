namespace Izotope.Core.Simulation;

/// <summary>
/// Пропорциональный бюджет мощности сканера: ширина сектора ↔ дальность луча.
/// Формула целочисленная: beamRange = BaseRange360 * 360 * scannerPowerPercent / (sectorWidth * 100).
/// Явный параметр scannerPowerPercent (100 = 100% базы) — хук под будущее свойство вещества корабля.
/// Никаких float/double/decimal.
/// </summary>
public static class ScannerPowerMath
{
    /// <summary>Базовая мощность сканера по умолчанию, процентов.</summary>
    public const int DefaultPowerPercent = 100;

    /// <summary>Минимальная ширина сектора, градусов.</summary>
    public const int MinSectorWidthDeg = 10;

    /// <summary>
    /// Дальность луча при полной мощности 100%.
    /// 360° → BaseRange360; 15° → 24×; 45° → 8×; 120° → 3×; 10° → 36× (если не режет потолок).
    /// </summary>
    public static long ComputeBeamRange(
        long baseRange360,
        int sectorWidthDeg,
        int scannerPowerPercent,
        long maxBeamRange = 0)
    {
        var safeBase = Math.Max(1L, baseRange360);
        var width = Math.Clamp(sectorWidthDeg, 1, 360);
        var power = Math.Max(0, scannerPowerPercent);
        if (power == 0)
            return 0;

        Int128 numerator = (Int128)safeBase * 360 * power;
        Int128 denominator = (Int128)width * 100;
        var raw = numerator / denominator;

        if (maxBeamRange > 0 && raw > maxBeamRange)
            return maxBeamRange;
        if (raw > long.MaxValue)
            return long.MaxValue;
        return Math.Max(1L, (long)raw);
    }
}
