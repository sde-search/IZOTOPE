namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленная математика круговых орбит: CORDIC sin/cos и чистая функция времени
/// для позиции. Без float/double/decimal.
/// </summary>
public static class OrbitMath
{
    public const long FullTurn = 1L << 30;
    public const long QuarterTurn = FullTurn / 4;
    public const long SinCosScale = 1_000_000_000L;
    public const long SecondsPerGameHour = 3600L;

    private const long CordicGain = 607252935L;

    private static readonly long[] AtanTable =
    [
        134217728, 79233351, 41864727, 21251189, 10666833, 5338616, 2669960,
        1335061, 667541, 333772, 166886, 83443, 41722, 20861, 10430, 5215,
        2608, 1304, 652, 326, 163, 81, 41, 20, 10, 5, 3, 1, 1, 0, 0,
    ];

    public static bool IsValid(OrbitSpec? orbit) => orbit is not null && orbit.IsValid;

    public static bool TryValidate(OrbitSpec? orbit, out IReadOnlyList<string> errors)
    {
        if (orbit is null)
        {
            errors = ["орбита не задана"];
            return false;
        }

        errors = orbit.Validate();
        return errors.Count == 0;
    }

    public static (long Cos, long Sin) SinCos(long angleUnits)
    {
        var angle = angleUnits % FullTurn;
        if (angle < 0)
            angle += FullTurn;

        var quadrant = (int)(angle / QuarterTurn);
        var rem = angle % QuarterTurn;

        var x = CordicGain;
        var y = 0L;
        var z = rem;
        for (var i = 0; i < AtanTable.Length; i++)
        {
            var dx = x >> i;
            var dy = y >> i;
            if (z >= 0)
            {
                x -= dy;
                y += dx;
                z -= AtanTable[i];
            }
            else
            {
                x += dy;
                y -= dx;
                z += AtanTable[i];
            }
        }

        return quadrant switch
        {
            0 => (x, y),
            1 => (-y, x),
            2 => (-x, -y),
            _ => (y, -x),
        };
    }

    public static long AngleUnits(OrbitSpec orbit, long simSeconds)
    {
        if (!IsValid(orbit))
            return 0;

        var periodSeconds = (Int128)orbit.PeriodTurns * SecondsPerGameHour;
        var epochSeconds = (Int128)orbit.EpochTurn * SecondsPerGameHour;
        var elapsed = (Int128)simSeconds - epochSeconds;
        var rem = elapsed % periodSeconds;
        if (rem < 0)
            rem += periodSeconds;

        var turnUnits = rem * FullTurn / periodSeconds;
        var phaseUnits = (Int128)orbit.PhasePermille * FullTurn / 1000;
        var angle = (turnUnits + phaseUnits) % FullTurn;
        if (angle < 0)
            angle += FullTurn;
        return (long)angle;
    }

    /// <summary>Точная секундная позиция (алиас Position; часы не используются, дрейф исключён).</summary>
    public static (long X, long Y) PositionAtSeconds(long starX, long starY, OrbitSpec orbit, long simSeconds) =>
        Position(starX, starY, orbit, simSeconds);

    public static (long X, long Y) Position(long starX, long starY, OrbitSpec orbit, long simSeconds)
    {
        if (!IsValid(orbit))
            return (starX, starY);

        var angle = AngleUnits(orbit, simSeconds);
        var (cos, sin) = SinCos(angle);
        return (
            starX + RoundScale((Int128)orbit.Radius * cos),
            starY + RoundScale((Int128)orbit.Radius * sin));
    }

    private static long RoundScale(Int128 scaled)
    {
        var den = (Int128)SinCosScale;
        if (scaled >= 0)
            return (long)((scaled + den / 2) / den);
        return (long)(-((-scaled + den / 2) / den));
    }
}
