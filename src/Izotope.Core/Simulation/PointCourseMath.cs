namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный пересчёт полярного вектора точки курса (bearingMillideg, distance)
/// в смещение (dx, dy) и целевую точку без float/double/decimal.
/// </summary>
public static class PointCourseMath
{
    public const long MaxPointCourseDistance = 10_000_000L;

    public static bool TryOffsetFromPolar(
        int bearingMillideg,
        long distance,
        out long dx,
        out long dy)
    {
        dx = 0;
        dy = 0;
        if (bearingMillideg < 0 || bearingMillideg >= 360_000)
            return false;
        if (distance <= 0 || distance > MaxPointCourseDistance)
            return false;

        var angleUnits = (long)((Int128)bearingMillideg * OrbitMath.FullTurn / 360_000);
        var (cos, sin) = OrbitMath.SinCos(angleUnits);
        dx = RoundScaled(distance, cos);
        dy = RoundScaled(distance, sin);
        return true;
    }

    public static bool TryAddCoords(
        long currentX,
        long currentY,
        long dx,
        long dy,
        out long targetX,
        out long targetY)
    {
        targetX = 0;
        targetY = 0;
        var x = (Int128)currentX + dx;
        var y = (Int128)currentY + dy;
        if (x < long.MinValue || x > long.MaxValue || y < long.MinValue || y > long.MaxValue)
            return false;
        targetX = (long)x;
        targetY = (long)y;
        return true;
    }

    private static long RoundScaled(long distance, long factor)
    {
        var scaled = (Int128)distance * factor;
        var den = (Int128)OrbitMath.SinCosScale;
        if (scaled >= 0)
            return (long)((scaled + den / 2) / den);
        return (long)(-((-scaled + den / 2) / den));
    }
}
