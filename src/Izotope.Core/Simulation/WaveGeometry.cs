namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленная геометрия распространяющейся волны (кольцо и направленный сектор 0..359°).
/// Никаких float/double/decimal.
/// </summary>
public static class WaveGeometry
{
    /// <summary>
    /// Проверяет, попала ли точка (targetX, targetY) в расширяющееся за тик кольцо (prevRadius, nextRadius].
    /// </summary>
    public static bool IsInWaveRing(
        long originX, long originY,
        long targetX, long targetY,
        long prevRadius, long nextRadius)
    {
        if (nextRadius <= prevRadius || nextRadius <= 0)
            return false;

        var distSq = DistSq(originX, originY, targetX, targetY);
        var prev = prevRadius > 0 ? new UInt128(0, (ulong)prevRadius) : UInt128.Zero;
        var next = new UInt128(0, (ulong)nextRadius);

        return distSq > prev * prev && distSq <= next * next;
    }

    /// <summary>
    /// Проверяет, лежит ли вектор от origin к target внутри сектора [angleStartDeg..angleEndDeg]
    /// (обход по возрастанию угла; поддерживает переход через 0°/360° и полный круг 360°).
    /// </summary>
    public static bool IsInSector(
        long originX, long originY,
        long targetX, long targetY,
        int angleStartDeg, int angleEndDeg)
    {
        var width = SectorWidth(angleStartDeg, angleEndDeg);
        if (width >= 360)
            return true;

        var dx = targetX - originX;
        var dy = targetY - originY;
        if (dx == 0 && dy == 0)
            return true;

        var (sx, sy) = DirectionTable.GetVector(angleStartDeg);
        var (ex, ey) = DirectionTable.GetVector(angleEndDeg);

        // Векторные произведения (в Int128 без переполнения):
        // cross(start, v) >= 0 -> v слева/по часовой от start;
        // cross(v, end) >= 0   -> v справа/до end.
        var cStart = Cross(sx, sy, dx, dy);
        var cEnd = Cross(dx, dy, ex, ey);

        if (width <= 180)
            return cStart >= 0 && cEnd >= 0;

        // Для широких секторов (> 180°): точка внутри, если она НЕ в дополнительном узком секторе
        return cStart >= 0 || cEnd >= 0;
    }

    /// <summary>
    /// Вычисляет ширину сектора в градусах (1..360).
    /// Если angleEnd - angleStart >= 360 или углы равны (при полном круге 0..360), возвращает 360.
    /// </summary>
    public static int SectorWidth(int angleStartDeg, int angleEndDeg)
    {
        if (angleEndDeg - angleStartDeg >= 360)
            return 360;

        var start = ((angleStartDeg % 360) + 360) % 360;
        var end = ((angleEndDeg % 360) + 360) % 360;
        var diff = end - start;
        if (diff <= 0) diff += 360;
        return diff;
    }

    /// <summary>
    /// Целочисленно определяет ближайший азимут (0..359°) от точки from к точке to
    /// через максимум скалярного произведения с DirectionTable (без Math.Atan2/double).
    /// </summary>
    public static int ApproximateBearingDeg(long fromX, long fromY, long toX, long toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        if (dx == 0 && dy == 0)
            return 0;

        var bestDeg = 0;
        var bestDot = Int128.MinValue;

        for (var deg = 0; deg < 360; deg++)
        {
            var (cx, cy) = DirectionTable.GetVector(deg);
            var dot = (Int128)dx * cx + (Int128)dy * cy;
            if (dot > bestDot)
            {
                bestDot = dot;
                bestDeg = deg;
            }
        }

        return bestDeg;
    }

    /// <summary>
    /// Продвижение радиуса волны за dtSeconds с сохранением остатка (при dt=3600 — ровно +speed).
    /// </summary>
    public static (long NewRadius, long NewRemainder) AdvanceRadius(
        long currentRadius,
        long maxRadius,
        long speedPerHour,
        long dtSeconds,
        long radiusRemainder = 0)
    {
        var step = IntegerRateAccumulator.Advance(
            new UInt128(0, (ulong)Math.Max(0L, speedPerHour)),
            dtSeconds,
            Math.Max(0L, radiusRemainder));
        var next = currentRadius + (long)step.WholeDelta;
        if (next > maxRadius)
            next = maxRadius;
        return (next, step.NewRemainder);
    }

    public static UInt128 DistSq(long x1, long y1, long x2, long y2)
    {
        var dx = x2 - x1;
        var dy = y2 - y1;
        var ax = dx < 0 ? (ulong)(-dx) : (ulong)dx;
        var ay = dy < 0 ? (ulong)(-dy) : (ulong)dy;
        return new UInt128(0, ax) * ax + new UInt128(0, ay) * ay;
    }

    private static Int128 Cross(long ax, long ay, long bx, long by) =>
        (Int128)ax * by - (Int128)ay * bx;
}
