using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Генерация координат 4-рукавной спиральной галактики:
/// ядро, логарифмические рукава, межрукавные войды со «звёздами-мостами»,
/// планеты на орбитах, очаги редких веществ и стартовый корабль.
/// </summary>
public sealed class EntityCoordinateGenerator
{
    private readonly GenesisConfig _config;
    private readonly NameGenerator _nameGen;
    private long _nextId;

    public EntityCoordinateGenerator(GenesisConfig config)
    {
        _config = config;
        _nameGen = new NameGenerator(config.Seed);
        _nextId = (long)Izotope.Core.Constants.SystemEntityIds.FirstEntityId;
    }

    public (List<WorldEntityRecord> Stars, List<WorldEntityRecord> Planets, WorldEntityRecord Ship) Generate()
    {
        var stars = GenerateSpiralStars();
        var planets = GeneratePlanets(stars);
        var ship = GeneratePlayerShip(stars, planets);
        return (stars, planets, ship);
    }

    /// <summary>
    /// Детерминированно генерирует очаги редких веществ в разных рукавах галактики.
    /// </summary>
    public IReadOnlyList<RareHotspot> GenerateHotspots()
    {
        var sg = _config.SpiralGalaxy;
        var rng = new System.Random(_config.Seed ^ 0x7777);
        var list = new List<RareHotspot>(sg.HotspotCount);

        for (var i = 0; i < sg.HotspotCount; i++)
        {
            var arm = i % Math.Max(1, sg.ArmCount);
            var r = sg.CoreRadius + (long)((sg.Radius - sg.CoreRadius) * (0.15 + rng.NextDouble() * 0.78));
            var theta = ArmAngle(arm, r, sg) + (rng.NextDouble() - 0.5) * 0.25;
            var x = (long)(Math.Cos(theta) * r);
            var y = (long)(Math.Sin(theta) * r);
            var radius = 150_000L + (long)(rng.NextDouble() * 110_000L);
            byte kind = (byte)(i % 2); // 0 = QuantumRift, 1 = SupernovaScar
            list.Add(new RareHotspot(x, y, radius, kind));
        }

        return list;
    }

    private List<WorldEntityRecord> GenerateSpiralStars()
    {
        var sg = _config.SpiralGalaxy;
        var minDist = Math.Max(1L, _config.StarGeneration.MinDistanceBetweenStars);
        var minDistSq = minDist * minDist;
        var grid = new Dictionary<(long, long), List<(long X, long Y)>>();
        var stars = new List<WorldEntityRecord>(sg.CoreStars + sg.ArmStars + sg.BridgeStars);
        var rng = new System.Random(_config.Seed ^ 0xABCD);

        void TryAddStar(long x, long y)
        {
            if (!InBounds(x, y)) return;
            if (!IsFarFromGrid(grid, x, y, minDist, minDistSq)) return;
            stars.Add(Make("Star", "SYS", x, y));
            AddToGrid(grid, x, y, minDist);
        }

        // 1. Галактическое ядро
        var coreAttempts = sg.CoreStars * 4;
        var coreCount = 0;
        for (var i = 0; i < coreAttempts && coreCount < sg.CoreStars; i++)
        {
            var u = rng.NextDouble();
            var r = sg.CoreRadius * Math.Pow(u, 0.75);
            var theta = rng.NextDouble() * Math.PI * 2;
            var before = stars.Count;
            TryAddStar((long)(Math.Cos(theta) * r), (long)(Math.Sin(theta) * r));
            if (stars.Count > before) coreCount++;
        }

        // 2. Спиральные рукава (равномерно по всем рукавам)
        var armCount = Math.Max(1, sg.ArmCount);
        var armAttempts = sg.ArmStars * 4;
        var placedArms = 0;
        for (var i = 0; i < armAttempts && placedArms < sg.ArmStars; i++)
        {
            var arm = placedArms % armCount;
            var t = rng.NextDouble();
            var r = sg.CoreRadius + (sg.Radius - sg.CoreRadius) * Math.Pow(t, 0.85);
            var baseTheta = ArmAngle(arm, r, sg);

            // Нормальное (колоколообразное) рассеяние поперёк рукава — оставляет чистые войды между рукавами
            var spread = (rng.NextDouble() + rng.NextDouble() + rng.NextDouble() - 1.5) / 1.5;
            var widthAtR = sg.ArmWidthBase * (0.7 + 0.6 * (r / sg.Radius));
            var perpAngle = baseTheta + Math.PI / 2;

            var x = (long)(Math.Cos(baseTheta) * r + Math.Cos(perpAngle) * spread * widthAtR);
            var y = (long)(Math.Sin(baseTheta) * r + Math.Sin(perpAngle) * spread * widthAtR);

            var before = stars.Count;
            TryAddStar(x, y);
            if (stars.Count > before) placedArms++;
        }

        // 3. «Звёзды-мосты» в межрукавных войдах (цепочки-перемычки + редкие одиночки)
        var bridgeChains = Math.Max(8, armCount * 4);
        var starsPerChain = Math.Max(10, (sg.BridgeStars * 3) / (4 * bridgeChains));
        var placedBridges = 0;

        for (var c = 0; c < bridgeChains && placedBridges < sg.BridgeStars; c++)
        {
            var armA = c % armCount;
            var armB = (armA + 1) % armCount;
            var r = sg.CoreRadius * 1.4 + (sg.Radius - sg.CoreRadius * 1.6) * ((c + 0.5) / bridgeChains);
            var thetaA = ArmAngle(armA, r, sg);
            var thetaB = ArmAngle(armB, r, sg);
            if (thetaB < thetaA) thetaB += Math.PI * 2;

            for (var s = 1; s <= starsPerChain && placedBridges < sg.BridgeStars; s++)
            {
                var frac = (double)s / (starsPerChain + 1);
                var theta = thetaA + (thetaB - thetaA) * frac + (rng.NextDouble() - 0.5) * 0.04;
                var rr = r + (rng.NextDouble() - 0.5) * 90_000.0;
                var before = stars.Count;
                TryAddStar((long)(Math.Cos(theta) * rr), (long)(Math.Sin(theta) * rr));
                if (stars.Count > before) placedBridges++;
            }
        }

        // Редкие блуждающие одиночные звёзды-мосты в войдах
        var strayAttempts = (sg.BridgeStars - placedBridges) * 5;
        for (var i = 0; i < strayAttempts && placedBridges < sg.BridgeStars; i++)
        {
            var r = sg.CoreRadius + rng.NextDouble() * (sg.Radius - sg.CoreRadius);
            var theta = rng.NextDouble() * Math.PI * 2;
            var before = stars.Count;
            TryAddStar((long)(Math.Cos(theta) * r), (long)(Math.Sin(theta) * r));
            if (stars.Count > before) placedBridges++;
        }

        return stars;
    }

    private static double ArmAngle(int armIndex, double r, GenesisConfig.SpiralGalaxyConfig sg)
    {
        var armOffset = armIndex * (Math.PI * 2.0 / Math.Max(1, sg.ArmCount));
        return armOffset + sg.ArmTwist * Math.Log(1.0 + r / Math.Max(1.0, sg.CoreRadius));
    }

    private List<WorldEntityRecord> GeneratePlanets(List<WorldEntityRecord> stars)
    {
        var pc = _config.PlanetGeneration;
        var rng = new System.Random(_config.Seed ^ 0x5678);
        var minDistSq = pc.MinDistanceBetweenPlanets * pc.MinDistanceBetweenPlanets;
        var planets = new List<WorldEntityRecord>(stars.Count * 5);

        foreach (var star in stars)
        {
            var count = rng.Next(pc.MinPlanetsPerStar, pc.MaxPlanetsPerStar + 1);
            var systemPlanets = new List<(long X, long Y)>(count);

            for (var p = 0; p < count; p++)
            {
                var tpl = rng.Next(2) == 0 ? "GasPlanet" : "RockyPlanet";
                for (var a = 0; a < 20; a++)
                {
                    var angle = rng.NextDouble() * Math.PI * 2;
                    var radius = pc.MinOrbitRadius + (long)(rng.NextDouble() * (pc.MaxOrbitRadius - pc.MinOrbitRadius));
                    var px = star.X + (long)(Math.Cos(angle) * radius);
                    var py = star.Y + (long)(Math.Sin(angle) * radius);
                    if (!InBounds(px, py)) continue;

                    var ok = true;
                    foreach (var (ex, ey) in systemPlanets)
                    {
                        if (DistSq(px, py, ex, ey) < minDistSq) { ok = false; break; }
                    }
                    if (!ok) continue;

                    systemPlanets.Add((px, py));
                    planets.Add(Make(tpl, tpl == "GasPlanet" ? "GPL" : "RPL", px, py));
                    break;
                }
            }
        }

        return planets;
    }

    private WorldEntityRecord GeneratePlayerShip(List<WorldEntityRecord> stars, List<WorldEntityRecord> planets)
    {
        // [STUB] Временная заглушка: спавним стартовый корабль рядом с планетой в среднем поясе
        // одного из рукавов (в 2000 ед. от неё), чтобы на старте гарантированно был контакт.
        if (planets.Count > 0)
        {
            var targetRadius = _config.SpiralGalaxy.Radius * 4 / 10; // ~2 000 000 (средний рукав)
            var anchor = planets[0];
            var bestScore = long.MaxValue;
            for (var i = 0; i < planets.Count; i++)
            {
                var p = planets[i];
                var d = (long)Math.Sqrt(DistSq(p.X, p.Y, 0, 0));
                var score = Math.Abs(d - targetRadius);
                if (score < bestScore)
                {
                    bestScore = score;
                    anchor = p;
                }
            }

            var sx = Math.Clamp(anchor.X - 2_000L, _config.World.MinX, _config.World.MaxX);
            var sy = anchor.Y;
            return Make("PlayerShip", "SHP", sx, sy);
        }

        return Make("PlayerShip", "SHP", 0, 0);
    }

    private static bool IsFarFromGrid(
        Dictionary<(long, long), List<(long X, long Y)>> grid,
        long x, long y, long cellSize, long minDistSq)
    {
        var cx = Math.DivRem(x, cellSize).Quotient;
        var cy = Math.DivRem(y, cellSize).Quotient;
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (!grid.TryGetValue((cx + dx, cy + dy), out var list)) continue;
                foreach (var (ex, ey) in list)
                {
                    if (DistSq(x, y, ex, ey) < minDistSq) return false;
                }
            }
        }
        return true;
    }

    private static void AddToGrid(
        Dictionary<(long, long), List<(long X, long Y)>> grid,
        long x, long y, long cellSize)
    {
        var key = (Math.DivRem(x, cellSize).Quotient, Math.DivRem(y, cellSize).Quotient);
        if (!grid.TryGetValue(key, out var list))
        {
            list = [];
            grid[key] = list;
        }
        list.Add((x, y));
    }

    private WorldEntityRecord Make(string tpl, string prefix, long x, long y) => new()
    {
        Id = _nextId++,
        TemplateName = tpl,
        DisplayName = _nameGen.Generate(prefix, (int)_nextId),
        X = x,
        Y = y,
        SlotsJson = "{}",
    };

    private bool InBounds(long x, long y) =>
        x >= _config.World.MinX && x <= _config.World.MaxX && y >= _config.World.MinY && y <= _config.World.MaxY;

    private static long DistSq(long x1, long y1, long x2, long y2)
    {
        var dx = x1 - x2;
        var dy = y1 - y2;
        return dx * dx + dy * dy;
    }
}
