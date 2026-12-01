namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный отбор контактов радара. Радиус задаётся снаружи, чтобы расти вместе с картой.
/// </summary>
public static class RadarSweep
{
    public static bool Hears(long originX, long originY, long x, long y, long radius)
    {
        if (radius < 0)
            return false;

        var distSq = IntegerMath.Square(x - originX) + IntegerMath.Square(y - originY);
        return distSq <= IntegerMath.Square(radius);
    }

    /// <summary>
    /// Шаблон открывается только в той же точке. Иначе контакт остаётся неизвестным.
    /// </summary>
    public static string ContactKind(long originX, long originY, long x, long y, string templateName)
    {
        if (originX == x && originY == y)
            return templateName;
        return "unknown";
    }
}
