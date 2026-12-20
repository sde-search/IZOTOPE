namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный накопитель суб-квантовых долей для real-time шагов dtSeconds.
/// При dtSeconds = 3600 результат совпадает с часовой моделью.
/// </summary>
public static class IntegerRateAccumulator
{
    public const long SecondsPerHour = 3600;

    public static AccumulatorStep Advance(UInt128 ratePerHour, long dtSeconds, long currentRemainder)
    {
        if (dtSeconds <= 0 || ratePerHour == UInt128.Zero)
            return new AccumulatorStep(UInt128.Zero, currentRemainder);

        var remainder = currentRemainder < 0 ? 0L : currentRemainder;
        var scaled = ratePerHour * (UInt128)dtSeconds + (UInt128)remainder;
        var whole = scaled / (UInt128)SecondsPerHour;
        var rem = (long)(scaled % (UInt128)SecondsPerHour);
        return new AccumulatorStep(whole, rem);
    }
}
