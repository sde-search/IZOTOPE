namespace Izotope.Core.Mechanics;

/// <summary>Чистая целочисленная математика расщепления (без float/double/decimal).</summary>
public static class DisintegrationMath
{
    public const int Scale = 1000;
    public const int SecondsPerHour = 3600;

    public static (UInt128 OutProtium, UInt128 Loss) Compute(UInt128 amount, int yieldPermille)
    {
        var yield = (UInt128)Math.Clamp(yieldPermille, 1, 1000);
        var quotient = amount / (UInt128)Scale;
        var remainder = amount % (UInt128)Scale;
        var outProtium = quotient * yield + (remainder * yield) / (UInt128)Scale;
        return (outProtium, amount - outProtium);
    }

    /// <summary>Скорость: rate × max(1, полезная масса свойства), насыщение long.MaxValue.</summary>
    public static long EffectiveRatePerHour(long ratePerHour, UInt128 usefulMass)
    {
        if (ratePerHour <= 0)
            return 0;
        var factor = usefulMass > UInt128.One ? usefulMass : UInt128.One;
        if (factor > (UInt128)long.MaxValue)
            return long.MaxValue;
        var rate = (UInt128)ratePerHour;
        if (rate > (UInt128)long.MaxValue / factor)
            return long.MaxValue;
        return (long)(rate * factor);
    }

    /// <summary>ceil(remaining × 3600 / rate) в целых секундах.</summary>
    public static UInt128 RemainingSeconds(UInt128 remaining, UInt128 ratePerHour)
    {
        if (remaining == UInt128.Zero || ratePerHour == UInt128.Zero)
            return UInt128.Zero;
        var q = remaining / ratePerHour;
        var r = remaining % ratePerHour;
        if (q > UInt128.MaxValue / (UInt128)SecondsPerHour)
            return UInt128.MaxValue;
        var baseSeconds = q * (UInt128)SecondsPerHour;
        if (r == UInt128.Zero)
            return baseSeconds;
        if (r > UInt128.MaxValue / (UInt128)SecondsPerHour)
            return UInt128.MaxValue;
        var remainderScaled = r * (UInt128)SecondsPerHour;
        var extra = remainderScaled / ratePerHour
            + (remainderScaled % ratePerHour == UInt128.Zero ? UInt128.Zero : UInt128.One);
        return baseSeconds > UInt128.MaxValue - extra ? UInt128.MaxValue : baseSeconds + extra;
    }
}
