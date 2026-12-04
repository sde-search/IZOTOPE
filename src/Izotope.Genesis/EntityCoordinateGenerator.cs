using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Генерация координат звёзд, планет и стартового корабля.
/// Использует пространственный грид для звёзд и локальную проверку орбит для планет системы.
/// </summary>
public sealed class EntityCoordinateGenerator
{
    private readonly GenesisConfig _config;
    private readonly NameGenerator _nameGen;
    private readonly Izotope.Core.Simulation.IntegerPerlinNoise _noise;
    private long _nextId;

    public EntityCoordinateGenerator(GenesisConfig config)
    {
        _config = config;
        _nameGen = new NameGenerator(config.Seed);
        _noise = new Izotope.Core.Simulation.IntegerPerlinNoise(config.Seed);
        _nextId = (long)Izotope.Core.Constants.SystemEntityIds.FirstEntityId;
    }

    public (List<WorldEntityRecord> Stars, List<WorldEntityRecord> Planets, WorldEntityRecord Ship) Generate()
    {
        var stars = GenerateStars();
        var planets = GeneratePlanets(stars);
        var ship = GeneratePlayerShip(stars, planets);
        return (stars, planets, ship);
    }

    private List<WorldEntityRecord> GenerateStars()
    {
        var stars = new List<WorldEntityRecord>();
        var w = _config.World;
        var sc = _config.StarGeneration;
        var nc = _config.PerlinNoise;
        var step = sc.MinDistanceBetweenClusters;
        var cellSize = Math.Max(1L, sc.MinDistanceBetweenStars);
        var minDistSq = sc.MinDistanceBetweenStars * sc.MinDistanceBetweenStars;
        var grid = new Dictionary<(long, long), List<(long X, long Y)>>();
        var rng = new System.Random(_config.Seed ^ 0xABCD);

        for (long gx = w.MinX + step; gx < w.MaxX && stars.Count < sc.MaxStars; gx += step)
        {
            for (long gy = w.MinY + step; gy < w.MaxY && stars.Count < sc.MaxStars; gy += step)
            {
                if (_noise.GetOctaveValue(gx / nc.Scale, gy / nc.Scale, nc.Octaves, nc.Persistence) < nc.ClusterThreshold)
                    continue;

                for (var a = 0; a < sc.AttemptsPerCandidate; a++)
                {
                    var sx = gx + (long)(rng.NextDouble() * sc.MaxDistanceBetweenStars * 2 - sc.MaxDistanceBetweenStars);
                    var sy = gy + (long)(rng.NextDouble() * sc.MaxDistanceBetweenStars * 2 - sc.MaxDistanceBetweenStars);
                    if (!InBounds(sx, sy)) continue;
                    if (!IsFarFromGrid(grid, sx, sy, cellSize, minDistSq)) continue;

                    stars.Add(Make("Star", "SYS", sx, sy));
                    AddToGrid(grid, sx, sy, cellSize);
                    break;
                }
            }
        }

        return stars;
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
        // [STUB] Временная заглушка: спавним стартовый корабль рядом с ближайшей к (0,0) планетой
        // (в пределах видимости сканера), чтобы на старте гарантированно был контакт.
        if (planets.Count > 0)
        {
            var anchor = planets[0];
            var bestDist = DistSq(anchor.X, anchor.Y, 0, 0);
            for (var i = 1; i < planets.Count; i++)
            {
                var d = DistSq(planets[i].X, planets[i].Y, 0, 0);
                if (d < bestDist)
                {
                    bestDist = d;
                    anchor = planets[i];
                }
            }

            var sx = Math.Clamp(anchor.X - 2_000L, _config.World.MinX, _config.World.MaxX);
            var sy = anchor.Y;
            return Make("PlayerShip", "SHP", sx, sy);
        }

        var sc = _config.PlayerShip;
        var rng = new System.Random(_config.Seed ^ 0x9ABC);
        for (var a = 0; a < 100; a++)
        {
            var sx = (long)(rng.NextDouble() * sc.SpawnRadius * 2 - sc.SpawnRadius);
            var sy = (long)(rng.NextDouble() * sc.SpawnRadius * 2 - sc.SpawnRadius);
            var ok = true;
            foreach (var s in stars)
            {
                if (DistSq(sx, sy, s.X, s.Y) < 5000L * 5000L) { ok = false; break; }
            }
            if (!ok) continue;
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
