using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Генерация координат звёзд, планет и стартового корабля.
/// Отделена от TigerBeetle-логики для соблюдения лимита строк.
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
        var ship = GeneratePlayerShip(stars);
        return (stars, planets, ship);
    }

    private List<WorldEntityRecord> GenerateStars()
    {
        var stars = new List<WorldEntityRecord>();
        var w = _config.World;
        var sc = _config.StarGeneration;
        var nc = _config.PerlinNoise;
        var step = sc.MinDistanceBetweenClusters;
        var rng = new System.Random(_config.Seed ^ 0xABCD);

        for (long gx = w.MinX + step; gx < w.MaxX && stars.Count < sc.MaxStars; gx += step)
        {
            for (long gy = w.MinY + step; gy < w.MaxY && stars.Count < sc.MaxStars; gy += step)
            {
                if (_noise.GetOctaveValue(gx / nc.Scale, gy / nc.Scale, nc.Octaves, nc.Persistence) < nc.ClusterThreshold) continue;
                for (var a = 0; a < sc.AttemptsPerCandidate; a++)
                {
                    var sx = gx + (long)(rng.NextDouble() * sc.MaxDistanceBetweenStars * 2 - sc.MaxDistanceBetweenStars);
                    var sy = gy + (long)(rng.NextDouble() * sc.MaxDistanceBetweenStars * 2 - sc.MaxDistanceBetweenStars);
                    if (!InBounds(sx, sy)) continue;
                    bool ok = true;
                    foreach (var e in stars) { if (DistSq(sx, sy, e.X, e.Y) < sc.MinDistanceBetweenStars * sc.MinDistanceBetweenStars) { ok = false; break; } }
                    if (!ok) continue;
                    stars.Add(Make("Star", "SYS", sx, sy));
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
        var planets = new List<WorldEntityRecord>();
        foreach (var star in stars)
        {
            var count = rng.Next(pc.MinPlanetsPerStar, pc.MaxPlanetsPerStar + 1);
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
                    bool ok = true;
                    foreach (var e in planets) { if (DistSq(px, py, e.X, e.Y) < pc.MinDistanceBetweenPlanets * pc.MinDistanceBetweenPlanets) { ok = false; break; } }
                    if (!ok) continue;
                    planets.Add(Make(tpl, tpl == "GasPlanet" ? "GPL" : "RPL", px, py));
                    break;
                }
            }
        }
        return planets;
    }

    private WorldEntityRecord GeneratePlayerShip(List<WorldEntityRecord> stars)
    {
        var sc = _config.PlayerShip;
        var rng = new System.Random(_config.Seed ^ 0x9ABC);
        for (var a = 0; a < 100; a++)
        {
            var sx = (long)(rng.NextDouble() * sc.SpawnRadius * 2 - sc.SpawnRadius);
            var sy = (long)(rng.NextDouble() * sc.SpawnRadius * 2 - sc.SpawnRadius);
            bool ok = true;
            foreach (var s in stars) { if (DistSq(sx, sy, s.X, s.Y) < 5000L * 5000L) { ok = false; break; } }
            if (!ok) continue;
            return Make("PlayerShip", "SHP", sx, sy);
        }
        return Make("PlayerShip", "SHP", 0, 0);
    }

    private WorldEntityRecord Make(string tpl, string prefix, long x, long y) => new()
    {
        Id = _nextId++, TemplateName = tpl,
        DisplayName = _nameGen.Generate(prefix, (int)_nextId),
        X = x, Y = y, SlotsJson = "{}",
    };

    private bool InBounds(long x, long y) => x >= _config.World.MinX && x <= _config.World.MaxX && y >= _config.World.MinY && y <= _config.World.MaxY;

    private static long DistSq(long x1, long y1, long x2, long y2) { var dx = x1 - x2; var dy = y1 - y2; return dx * dx + dy * dy; }
}