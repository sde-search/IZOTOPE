using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный 3-слойный расчёт состава космического тела по координатам (X, Y):
/// - Слой А: радиальный градиент от ядра к окраинам;
/// - Слой Б: региональные химические провинции (шум Перлина крупного масштаба);
/// - Слой В: локальные очаги редких веществ (0% вне очагов).
/// Сумма возвращаемых весов всегда равна 1000.
/// </summary>
public sealed class RegionalCompositionProfile
{
    private const long TotalPermille = 1000;

    private readonly long _galaxyRadius;
    private readonly long _provinceScale;
    private readonly IReadOnlyList<RareHotspot> _hotspots;
    private readonly IntegerPerlinNoise _metalNoise;
    private readonly IntegerPerlinNoise _bioNoise;
    private readonly IntegerPerlinNoise _siliconNoise;
    private readonly IntegerPerlinNoise _gasNoise;

    public RegionalCompositionProfile(
        int seed,
        long galaxyRadius,
        long provinceScale,
        IReadOnlyList<RareHotspot> hotspots)
    {
        _galaxyRadius = Math.Max(1L, galaxyRadius);
        _provinceScale = Math.Max(1L, provinceScale);
        _hotspots = hotspots;
        _metalNoise = new IntegerPerlinNoise(seed ^ 0x1111);
        _bioNoise = new IntegerPerlinNoise(seed ^ 0x2222);
        _siliconNoise = new IntegerPerlinNoise(seed ^ 0x3333);
        _gasNoise = new IntegerPerlinNoise(seed ^ 0x4444);
    }

    public IReadOnlyList<(LedgerId Substance, ulong Weight)> GetComposition(string templateName, long x, long y)
    {
        return templateName switch
        {
            EntityTemplates.Star => BuildStar(x, y),
            EntityTemplates.RockyPlanet => BuildRockyPlanet(x, y),
            EntityTemplates.GasPlanet => BuildGasPlanet(x, y),
            _ => EntityCompositions.ByTemplate.TryGetValue(templateName, out var fallback) ? fallback : [],
        };
    }

    private IReadOnlyList<(LedgerId, ulong)> BuildStar(long x, long y)
    {
        var (core, _, rim) = RadialFactors(x, y);
        var gasBias = SampleBias(_gasNoise, x, y, 160);
        var rift = HotspotIntensity(x, y, kind: 0);
        var scar = HotspotIntensity(x, y, kind: 1);

        long solar = Math.Clamp(520 + (core * 220) / 1000 - (rim * 220) / 1000 - gasBias, 120, 820);
        long corona = Math.Clamp(320 + gasBias, 100, 600);
        long dwarf = Math.Clamp(80 + (rim * 340) / 1000 - (core * 60) / 1000, 20, 520);
        long magnetar = (rift * 250 + scar * 150) / 1000;

        return Normalize([
            (SubstanceLedgers.SolarCore, solar),
            (SubstanceLedgers.CoronaPlasma, corona),
            (SubstanceLedgers.DwarfAsh, dwarf),
            (SubstanceLedgers.MagnetarCrust, magnetar),
        ]);
    }

    private IReadOnlyList<(LedgerId, ulong)> BuildRockyPlanet(long x, long y)
    {
        var (core, mid, rim) = RadialFactors(x, y);
        var metalBias = SampleBias(_metalNoise, x, y, 220);
        var bioBias = SampleBias(_bioNoise, x, y, 160);
        var siliconBias = SampleBias(_siliconNoise, x, y, 180);
        var scar = HotspotIntensity(x, y, kind: 1);

        long basalt = Math.Clamp(420 - metalBias / 2 - siliconBias / 2 + (rim * 80) / 1000, 120, 700);
        long iron = Math.Clamp(180 + (core * 160) / 1000 + metalBias, 30, 500);
        long silicon = Math.Clamp(150 + (mid * 80) / 1000 + siliconBias, 30, 420);
        long fertile = Math.Clamp(40 + (mid * 160) / 1000 - (core * 30) / 1000 - (rim * 30) / 1000 + bioBias, 0, 350);
        long permafrost = Math.Clamp(30 + (rim * 240) / 1000 - (core * 25) / 1000 - bioBias / 2, 0, 420);
        long radShale = (scar * 220) / 1000;

        return Normalize([
            (SubstanceLedgers.BasaltRegolith, basalt),
            (SubstanceLedgers.IronVeins, iron),
            (SubstanceLedgers.SilicateSand, silicon),
            (SubstanceLedgers.FertileSilt, fertile),
            (SubstanceLedgers.Permafrost, permafrost),
            (SubstanceLedgers.RadShale, radShale),
        ]);
    }

    private IReadOnlyList<(LedgerId, ulong)> BuildGasPlanet(long x, long y)
    {
        var (core, mid, rim) = RadialFactors(x, y);
        var gasBias = SampleBias(_gasNoise, x, y, 200);
        var rift = HotspotIntensity(x, y, kind: 0);

        long cloud = Math.Clamp(520 + (mid * 100) / 1000 - gasBias, 150, 780);
        long ammonia = Math.Clamp(220 + (rim * 180) / 1000 + gasBias, 60, 520);
        long deepCore = Math.Clamp(120 + (core * 180) / 1000, 40, 400);
        long metallicH = (rift * 280) / 1000;

        return Normalize([
            (SubstanceLedgers.CloudGas, cloud),
            (SubstanceLedgers.StormAmmonia, ammonia),
            (SubstanceLedgers.DeepCoreSlurry, deepCore),
            (SubstanceLedgers.MetallicHydrogen, metallicH),
        ]);
    }

    private (long Core, long Mid, long Rim) RadialFactors(long x, long y)
    {
        var ax = x < 0 ? (ulong)(-x) : (ulong)x;
        var ay = y < 0 ? (ulong)(-y) : (ulong)y;
        var dist = (long)IntegerMath.Sqrt(new UInt128(0, ax) * ax + new UInt128(0, ay) * ay);
        var ratio = Math.Clamp((dist * 1000) / _galaxyRadius, 0, 1000);

        var core = Math.Clamp(1000 - (ratio * 1000) / 450, 0, 1000);
        var rim = Math.Clamp(((ratio - 450) * 1000) / 550, 0, 1000);
        var midDist = Math.Abs(ratio - 450);
        var mid = Math.Clamp(1000 - (midDist * 1000) / 450, 0, 1000);
        return (core, mid, rim);
    }

    private long SampleBias(IntegerPerlinNoise noise, long x, long y, long amplitude)
    {
        var val = noise.GetOctaveValue(x / _provinceScale, y / _provinceScale, 2, 50);
        return ((val - 50) * amplitude) / 50;
    }

    private long HotspotIntensity(long x, long y, byte kind)
    {
        long best = 0;
        for (var i = 0; i < _hotspots.Count; i++)
        {
            var h = _hotspots[i];
            if (h.Kind != kind || h.Radius <= 0) continue;

            var dx = x - h.X;
            var dy = y - h.Y;
            var ax = dx < 0 ? (ulong)(-dx) : (ulong)dx;
            var ay = dy < 0 ? (ulong)(-dy) : (ulong)dy;
            if (ax >= (ulong)h.Radius || ay >= (ulong)h.Radius) continue;

            var dist = (long)IntegerMath.Sqrt(new UInt128(0, ax) * ax + new UInt128(0, ay) * ay);
            if (dist >= h.Radius) continue;

            var intensity = ((h.Radius - dist) * 1000) / h.Radius;
            if (intensity > best) best = intensity;
        }
        return best;
    }

    private static IReadOnlyList<(LedgerId, ulong)> Normalize((LedgerId Substance, long Raw)[] items)
    {
        long sum = 0;
        foreach (var (_, raw) in items)
            if (raw > 0) sum += raw;

        if (sum <= 0)
            return [(items[0].Substance, (ulong)TotalPermille)];

        var result = new List<(LedgerId, ulong)>(items.Length);
        ulong allocated = 0;
        var primaryIdx = 0;
        ulong maxW = 0;

        foreach (var (sub, raw) in items)
        {
            if (raw <= 0) continue;
            var w = (ulong)((raw * TotalPermille) / sum);
            if (w == 0) continue;
            if (w > maxW)
            {
                maxW = w;
                primaryIdx = result.Count;
            }
            result.Add((sub, w));
            allocated += w;
        }

        if (result.Count == 0)
            return [(items[0].Substance, (ulong)TotalPermille)];

        var leftover = (ulong)TotalPermille - allocated;
        if (leftover > 0)
        {
            var (sub, w) = result[primaryIdx];
            result[primaryIdx] = (sub, w + leftover);
        }

        return result;
    }
}
