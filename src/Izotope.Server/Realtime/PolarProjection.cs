namespace Izotope.Server.Realtime;

/// <summary>
/// Эгоцентричная полярная проекция. Система углов совпадает с DirectionTable:
/// 0° = +X, 90° = +Y, 180° = -X, 270° = -Y; углы возрастают по часовой стрелке при Y вниз.
/// Тригонометрия намеренно живёт в Izotope.Server (в Core запрещены float/double/decimal).
/// </summary>
public static class PolarProjection
{
    public static (double BearingDeg, double Distance) Compute(
        long observerX,
        long observerY,
        long targetX,
        long targetY)
    {
        if (observerX == targetX && observerY == targetY)
            return (0.0, 0.0);

        var dx = (double)targetX - observerX;
        var dy = (double)targetY - observerY;
        var degrees = Math.Atan2(dy, dx) * 180.0 / Math.PI;
        if (degrees < 0)
            degrees += 360.0;
        degrees %= 360.0;
        if (degrees < 0)
            degrees += 360.0;

        var rounded = Math.Round(degrees, 1, MidpointRounding.AwayFromZero);
        if (rounded >= 360.0 || rounded < 0.0)
            rounded = 0.0;
        var distance = Math.Sqrt(dx * dx + dy * dy);
        return (rounded, distance);
    }
}
