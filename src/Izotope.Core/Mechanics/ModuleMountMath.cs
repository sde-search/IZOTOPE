using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Чистая целочисленная математика монтажа ShipModule на корабль-носитель:
/// радиус монтажа, лимит слотов и расстояние без float/double/decimal.
/// </summary>
public static class ModuleMountMath
{
    public const long DefaultMountRadius = 5_000;
    public const int MaxMountedModulesPerShip = 6;

    public static bool IsWithinMountRange(
        long x1, long y1, long x2, long y2, long maxRadius)
    {
        if (maxRadius < 0)
            return false;
        var radius = new UInt128(0, (ulong)maxRadius);
        return WaveGeometry.DistSq(x1, y1, x2, y2) <= radius * radius;
    }

    public static UInt128 ComputeDistance(long x1, long y1, long x2, long y2) =>
        IntegerMath.Sqrt(WaveGeometry.DistSq(x1, y1, x2, y2));
}
