using Izotope.Core.Simulation;

namespace Izotope.Infrastructure.World;

/// <summary>
/// Детерминированный расчёт координат очагов редких веществ спиральной галактики.
/// Используется совместно в Izotope.Genesis и в технической карте Izotope.Server.
/// </summary>
public static class SpiralHotspotBuilder
{
    public static IReadOnlyList<RareHotspot> Build(
        int seed,
        long radius,
        long coreRadius,
        int armCount,
        double armTwist,
        int hotspotCount)
    {
        var count = Math.Max(1, armCount);
        var armRng = new System.Random(seed ^ 0x31415);
        var step = (Math.PI * 2.0) / count;

        var baseAngles = new double[count];
        var twists = new double[count];
        var lengthFactors = new double[count];
        var waveAmps = new double[count];
        var waveFreqs = new double[count];
        var wavePhases = new double[count];

        for (var i = 0; i < count; i++)
        {
            baseAngles[i] = i * step + (armRng.NextDouble() - 0.5) * 0.55;
            twists[i] = armTwist * (0.78 + armRng.NextDouble() * 0.44);
            lengthFactors[i] = 0.76 + armRng.NextDouble() * 0.24;
            _ = armRng.NextDouble(); // widthFactor (сохраняем порядок RNG как в EntityCoordinateGenerator)
            waveAmps[i] = 0.08 + armRng.NextDouble() * 0.14;
            waveFreqs[i] = 1.5 + armRng.NextDouble() * 2.5;
            wavePhases[i] = armRng.NextDouble() * Math.PI * 2.0;
            _ = armRng.NextDouble(); // spurStart
            _ = armRng.Next(2);      // spurSign
            _ = armRng.NextDouble(); // spurOffset
        }

        var rng = new System.Random(seed ^ 0x7777);
        var list = new List<RareHotspot>(hotspotCount);

        for (var i = 0; i < hotspotCount; i++)
        {
            var idx = i % count;
            var maxR = radius * lengthFactors[idx];
            var r = coreRadius + (long)((maxR - coreRadius) * (0.18 + rng.NextDouble() * 0.76));
            var normR = r / Math.Max(1.0, radius);
            var spiral = baseAngles[idx] + twists[idx] * Math.Log(1.0 + r / Math.Max(1.0, coreRadius));
            var wave = waveAmps[idx] * Math.Sin(normR * Math.PI * waveFreqs[idx] + wavePhases[idx]);
            var theta = spiral + wave + (rng.NextDouble() - 0.5) * 0.35;

            var x = (long)(Math.Cos(theta) * r);
            var y = (long)(Math.Sin(theta) * r);
            var spotRadius = 160_000L + (long)(rng.NextDouble() * 120_000L);
            list.Add(new RareHotspot(x, y, spotRadius, (byte)(i % 2)));
        }

        return list;
    }
}
