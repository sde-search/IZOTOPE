namespace Izotope.Core.Simulation;

/// <summary>
/// Шаг уведомлений о топливе: каждые 10% ёмкости бака (не меньше 1 кванта).
/// Bucket(ceil(balance / step)) меняется при пересечении очередной границы 10% расхода.
/// </summary>
public static class FuelNotificationMath
{
    public static UInt128 Step(UInt128 tankCapacity) =>
        tankCapacity < new UInt128(0, 10) ? new UInt128(0, 1) : tankCapacity / 10;

    public static UInt128 ConsumedBucket(UInt128 currentFuel, UInt128 tankCapacity)
    {
        var step = Step(tankCapacity);
        return (currentFuel + step - UInt128.One) / step;
    }

    public static int PercentRemaining(UInt128 currentFuel, UInt128 tankCapacity)
    {
        if (tankCapacity == UInt128.Zero)
            return 0;
        var percent = currentFuel * 100 / tankCapacity;
        return (int)(percent > 100 ? 100 : percent);
    }
}
