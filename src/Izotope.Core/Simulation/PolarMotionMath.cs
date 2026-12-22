namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленная полярная кинематика: скорость орбиты, курс наблюдателя и
/// скорости изменения пеленга/дистанции. Без float/double/decimal.
/// Скорости в микро-единицах (1e-6) в секунду, угловые — в микро-градусах в секунду.
/// </summary>
public static class PolarMotionMath
{
    public const long MicroScale = 1_000_000L;
    private const long TwoPiE9 = 6_283_185_307L;
    private const long RadToDegE9 = 57_295_779_513L;

    /// <summary>Вектор касательной скорости орбитального тела (микро-ед./с).</summary>
    public static (long VxMicroPerSec, long VyMicroPerSec) OrbitVelocity(
        OrbitSpec? orbit,
        long simSeconds)
    {
        if (orbit is null || !orbit.IsValid)
            return (0, 0);

        var periodSeconds = (Int128)orbit.PeriodTurns * OrbitMath.SecondsPerGameHour;
        if (periodSeconds <= 0)
            return (0, 0);

        // θ(t) = 2π·t/period + phase; v = R·ω·(−sin θ, cos θ).
        var angle = OrbitMath.AngleUnits(orbit, simSeconds);
        var (cos, sin) = OrbitMath.SinCos(angle);
        var factor = (Int128)orbit.Radius * MicroScale * TwoPiE9;
        var denominator = (Int128)OrbitMath.SinCosScale * 1_000_000_000L * periodSeconds;
        var vx = RoundDiv(-(factor * sin), denominator);
        var vy = RoundDiv(factor * cos, denominator);
        return (ClampLong(vx), ClampLong(vy));
    }

    /// <summary>Вектор скорости корабля по азимуту 0..359° (микро-ед./с).</summary>
    public static (long VxMicroPerSec, long VyMicroPerSec) HeadingVelocity(
        int headingDeg,
        long speedPerHour)
    {
        if (speedPerHour <= 0)
            return (0, 0);

        var (cos, sin) = DirectionTable.GetVector(headingDeg);
        var factor = (Int128)speedPerHour * MicroScale;
        var denominator = (Int128)DirectionTable.Scale * OrbitMath.SecondsPerGameHour;
        return (
            ClampLong(RoundDiv(factor * cos, denominator)),
            ClampLong(RoundDiv(factor * sin, denominator)));
    }

    /// <summary>Вектор скорости корабля к точке (dx, dy) со скоростью speed (ед./ч).</summary>
    public static (long VxMicroPerSec, long VyMicroPerSec) VectorVelocity(
        long dx,
        long dy,
        long speedPerHour)
    {
        if (speedPerHour <= 0 || (dx == 0 && dy == 0))
            return (0, 0);

        var distSq = (Int128)dx * dx + (Int128)dy * dy;
        var isNegative = distSq < 0;
        var abs = isNegative ? -distSq : distSq;
        var dist = (Int128)IntegerMath.Sqrt((UInt128)abs);
        if (dist <= 0)
            return (0, 0);

        var factor = (Int128)speedPerHour * MicroScale;
        var denominator = dist * OrbitMath.SecondsPerGameHour;
        return (
            ClampLong(RoundDiv(factor * dx, denominator)),
            ClampLong(RoundDiv(factor * dy, denominator)));
    }

    /// <summary>
    /// Скорости изменения пеленга и дистанции цели относительно наблюдателя.
    /// dx/dy и relV — координаты и относительная скорость в микро-ед./с.
    /// </summary>
    public static (long BearingRateMicroDegPerSec, long DistanceRateMicroUnitsPerSec) RelativeRates(
        long dx,
        long dy,
        long relVxMicroPerSec,
        long relVyMicroPerSec)
    {
        if (dx == 0 && dy == 0)
            return (0, 0);

        var x = (Int128)dx;
        var y = (Int128)dy;
        var vx = (Int128)relVxMicroPerSec;
        var vy = (Int128)relVyMicroPerSec;
        var distSq = x * x + y * y;
        var absSq = distSq < 0 ? -distSq : distSq;
        var distance = (Int128)IntegerMath.Sqrt((UInt128)absSq);

        var dot = x * vx + y * vy;
        var distanceRate = distance <= 0 ? 0 : RoundDiv(dot, distance);

        // dθ/dt = (r × v) / |r|²; здесь уже микро-рад/с, переводим в микро-градусы/с.
        var cross = x * vy - y * vx;
        var bearingRate = RoundDiv(cross * RadToDegE9, distSq * 1_000_000_000L);
        return (ClampLong(bearingRate), ClampLong(distanceRate));
    }

    private static long ClampLong(Int128 value)
    {
        if (value > long.MaxValue)
            return long.MaxValue;
        if (value < long.MinValue)
            return long.MinValue;
        return (long)value;
    }

    private static Int128 RoundDiv(Int128 numerator, Int128 denominator)
    {
        if (denominator == 0)
            return 0;
        if (denominator < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        if (numerator >= 0)
            return (numerator + denominator / 2) / denominator;
        return -((-numerator + denominator / 2) / denominator);
    }
}
