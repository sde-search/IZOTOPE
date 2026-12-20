using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

public static partial class MiningMath
{
    public static UInt128 DistanceSquared(long x1, long y1, long x2, long y2)
    {
        var dx = (Int128)x2 - x1;
        var dy = (Int128)y2 - y1;
        var ax = dx < 0 ? (UInt128)(-dx) : (UInt128)dx;
        var ay = dy < 0 ? (UInt128)(-dy) : (UInt128)dy;
        return SaturatingAdd(SaturatingSquare(ax), SaturatingSquare(ay));
    }

    public static long DistanceUnits(long x1, long y1, long x2, long y2)
    {
        var root = IntegerMath.Sqrt(DistanceSquared(x1, y1, x2, y2));
        return root > (UInt128)long.MaxValue ? long.MaxValue : (long)root;
    }

    public static int DistanceFactorPermille(long distanceUnits, long radiusUnits)
    {
        if (radiusUnits <= 0)
            return 0;
        if (distanceUnits <= 0)
            return Scale;
        if (distanceUnits >= radiusUnits)
            return 0;

        var factor = (UInt128)(radiusUnits - distanceUnits)
            * (UInt128)Scale
            / (UInt128)radiusUnits;
        return factor > (UInt128)Scale ? Scale : (int)factor;
    }

    public static UInt128 EffectiveNumerator(
        long ratePerHour,
        int efficiencyPermille,
        int distanceFactorPermille)
    {
        if (ratePerHour <= 0)
            return UInt128.Zero;

        var efficiency = efficiencyPermille < 0
            ? 0
            : efficiencyPermille > Scale ? Scale : efficiencyPermille;
        var factor = distanceFactorPermille < 0
            ? 0
            : distanceFactorPermille > Scale ? Scale : distanceFactorPermille;

        return (UInt128)ratePerHour * (UInt128)efficiency * (UInt128)factor;
    }

    public static (UInt128 Planned, UInt128 Progress) Accumulate(
        UInt128 progress,
        UInt128 numerator)
    {
        var scale = (UInt128)AccumulatorScale;
        var remainder = progress % scale;
        var total = numerator > UInt128.MaxValue - remainder
            ? UInt128.MaxValue
            : remainder + numerator;
        return (total / scale, total % scale);
    }

    /// <summary>
    /// Шаг добычи за dtSeconds: effectiveNumeratorPerHour масштабируется 1/(AccumulatorScale*3600).
    /// Остаток хранится до накопления целого кванта.
    /// </summary>
    public static (UInt128 Planned, UInt128 Progress) AccumulateDt(
        UInt128 progress,
        UInt128 effectiveNumeratorPerHour,
        long dtSeconds)
    {
        if (dtSeconds <= 0 || effectiveNumeratorPerHour == UInt128.Zero)
            return (UInt128.Zero, progress);

        var scale = (UInt128)AccumulatorScale * (UInt128)IntegerRateAccumulator.SecondsPerHour;
        var total = progress + effectiveNumeratorPerHour * (UInt128)dtSeconds;
        return (total / scale, total % scale);
    }

    public static bool IsAllowedTarget(
        string targetFilter,
        string templateName,
        long? targetControllerId,
        long? minerControllerId)
    {
        if (IsPlayerShip(templateName))
            return false;
        if (!TargetKindAllowed(targetFilter, templateName))
            return false;
        if (IsStar(templateName) || IsPlanet(templateName))
            return true;
        return targetControllerId == null || targetControllerId == minerControllerId;
    }

    private static UInt128 SaturatingSquare(UInt128 value)
    {
        if (value == UInt128.Zero)
            return UInt128.Zero;
        return value > UInt128.MaxValue / value ? UInt128.MaxValue : value * value;
    }
}
