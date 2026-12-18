namespace Izotope.Core.Mechanics;

/// <summary>Детерминированный поиск ближайшей свободной точки для результата производства.</summary>
public static class CraftPlacement
{
    /// <summary>
    /// Перебирает кольца Чебышёва r = 0..maxRadius. Внутри кольца кандидаты
    /// упорядочены по (dx²+dy², |dx|, |dy|, dx, dy): сначала ближайшие по
    /// расстоянию, затем меньший |dx|, меньший |dy|, меньший dx и меньший dy.
    /// При skipCenter и r = 0 центральная точка пропускается.
    /// </summary>
    public static (long X, long Y) NearestFree(
        long centerX,
        long centerY,
        bool skipCenter,
        Func<long, long, bool> isBlocked,
        int maxRadius = 128)
    {
        foreach (var (x, y) in Candidates(centerX, centerY, skipCenter, maxRadius))
        {
            if (isBlocked(x, y))
                continue;
            return (x, y);
        }

        throw new InvalidOperationException("Нет свободной точки рядом со станцией.");
    }

    /// <summary>Асинхронный вариант: проверка занятости точки может ходить в хранилище.</summary>
    public static async Task<(long X, long Y)> NearestFreeAsync(
        long centerX,
        long centerY,
        bool skipCenter,
        Func<long, long, Task<bool>> isBlockedAsync,
        int maxRadius = 128)
    {
        foreach (var (x, y) in Candidates(centerX, centerY, skipCenter, maxRadius))
        {
            if (await isBlockedAsync(x, y))
                continue;
            return (x, y);
        }

        throw new InvalidOperationException("Нет свободной точки рядом со станцией.");
    }

    private static IEnumerable<(long X, long Y)> Candidates(
        long centerX,
        long centerY,
        bool skipCenter,
        int maxRadius)
    {
        for (var radius = 0; radius <= maxRadius; radius++)
        {
            var candidates = new List<(int Dx, int Dy, long Dist2)>();
            if (radius == 0)
            {
                if (!skipCenter)
                    candidates.Add((0, 0, 0));
            }
            else
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    for (var dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                            continue;
                        candidates.Add((dx, dy, (long)dx * dx + (long)dy * dy));
                    }
                }

                candidates.Sort(CompareCandidate);
            }

            foreach (var candidate in candidates)
            {
                if (!TryOffset(centerX, candidate.Dx, out var x)
                    || !TryOffset(centerY, candidate.Dy, out var y))
                    continue;
                yield return (x, y);
            }
        }
    }

    private static int CompareCandidate(
        (int Dx, int Dy, long Dist2) left,
        (int Dx, int Dy, long Dist2) right)
    {
        var compare = left.Dist2.CompareTo(right.Dist2);
        if (compare != 0)
            return compare;
        compare = Math.Abs(left.Dx).CompareTo(Math.Abs(right.Dx));
        if (compare != 0)
            return compare;
        compare = Math.Abs(left.Dy).CompareTo(Math.Abs(right.Dy));
        if (compare != 0)
            return compare;
        compare = left.Dx.CompareTo(right.Dx);
        if (compare != 0)
            return compare;
        return left.Dy.CompareTo(right.Dy);
    }

    private static bool TryOffset(long center, int delta, out long result)
    {
        if (delta >= 0)
        {
            if (center > long.MaxValue - delta)
            {
                result = 0;
                return false;
            }
        }
        else if (center < long.MinValue - delta)
        {
            result = 0;
            return false;
        }

        result = center + delta;
        return true;
    }
}
