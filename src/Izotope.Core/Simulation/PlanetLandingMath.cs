namespace Izotope.Core.Simulation;

/// <summary>Чистая классификация положения корабля относительно планеты: space / orbit / landed.</summary>
public static class PlanetLandingMath
{
    public const long OrbitRadius = 64L;

    public static string ClassifyStatus(
        bool hasLandedState,
        long? nearbyPlanetId,
        long? distanceToPlanet)
    {
        if (hasLandedState)
            return "landed";
        if (nearbyPlanetId.HasValue
            && distanceToPlanet.HasValue
            && IsWithinOrbitRadius(distanceToPlanet.Value))
            return "orbit";
        return "space";
    }

    public static bool IsWithinOrbitRadius(long distance) =>
        distance >= 0 && distance <= OrbitRadius;

    public static bool IsWithinOrbitRadius(long x1, long y1, long x2, long y2) =>
        WaveGeometry.DistSq(x1, y1, x2, y2) <= (UInt128)OrbitRadius * OrbitRadius;

    public static long DistanceUnits(long x1, long y1, long x2, long y2)
    {
        var root = IntegerMath.Sqrt(WaveGeometry.DistSq(x1, y1, x2, y2));
        return root > (UInt128)long.MaxValue ? long.MaxValue : (long)root;
    }
}
