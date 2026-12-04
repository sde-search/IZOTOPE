using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Генерация координат асимметричной 4-рукавной спиральной галактики:
/// - мягкое ядро,
/// - уникальные по углу/закрутке/длине/ширине объёмные рукава со шпорами и рассеянным гало,
/// - межрукавные войды со «звёздами-мостами»,
/// - строгое разнесение звёздных систем (>= minDistanceBetweenStars), чтобы орбиты не сливались.
/// </summary>
public sealed class EntityCoordinateGenerator
{
    private readonly GenesisConfig _config;
    private readonly NameGenerator _nameGen;
    private long _nextId;

    private readonly record struct ArmProfile(
        double BaseAngle,
        double Twist,
        double LengthFactor,
        double WidthFactor,
        double WaveAmp,
        double WaveFreq,
        double WavePhase,
        double SpurStartFrac,
        double SpurAngleOffset);

    public EntityCoordinateGenerator(GenesisConfig config)
    {
        _config = config;
        _nameGen = new NameGenerator(config.Seed);
        _nextId = (long)Izotope.Core.Constants.SystemEntityIds.FirstEntityId;
    }

    public (List<WorldEntityRecord> Stars, List<WorldEntityRecord> Planets, WorldEntityRecord Ship) Generate()
    {
        var arms = BuildArmProfiles();
        var stars = GenerateSpiralStars(arms);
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
        var arms = BuildArmProfiles();
        var rng = new System.Random(_config.Seed ^ 0x7777);
        var list = new List<RareHotspot>(sg.HotspotCount);

        for (var i = 0; i < sg.HotspotCount; i++)
        {
            var arm = arms[i % arms.Length];
            var maxR = sg.Radius * arm.LengthFactor;
            var r = sg.CoreRadius + (long)((maxR - sg.CoreRadius) * (0.18 + rng.NextDouble() * 0.76));
            var theta = ArmAngle(arm, r, sg) + (rng.NextDouble() - 0.5) * 0.35;
            var x = (long)(Math.Cos(theta) * r);
            var y = (long)(Math.Sin(theta) * r);
            var radius = 160_000L + (long)(rng.NextDouble() * 120_000L);
            byte kind = (byte)(i % 2); // 0 = QuantumRift, 1 = SupernovaScar
            list.Add(new RareHotspot(x, y, radius, kind));
        }

        return list;
    }

    private ArmProfile[] BuildArmProfiles()
    {
        var sg = _config.SpiralGalaxy;
        var count = Math.Max(1, sg.ArmCount);
        var rng = new System.Random(_config.Seed ^ 0x31415);
        var profiles = new ArmProfile[count];
        var step = (Math.PI * 2.0) / count;

        for (var i = 0; i < count; i++)
        {
            var angleJitter = (rng.NextDouble() - 0.5) * 0.55; // до ±16° асимметрии
            var twist = sg.ArmTwist * (0.78 + rng.NextDouble() * 0.44);
            var lengthFactor = 0.76 + rng.NextDouble() * 0.24; // от 76% до 100% радиуса
            var widthFactor = 0.80 + rng.NextDouble() * 0.50;
            var waveAmp = 0.08 + rng.NextDouble() * 0.14;
            var waveFreq = 1.5 + rng.NextDouble() * 2.5;
            var wavePhase = rng.NextDouble() * Math.PI * 2.0;
            var spurStart = 0.32 + rng.NextDouble() * 0.34;
            var spurOffset = (rng.Next(2) == 0 ? 1.0 : -1.0) * (0.28 + rng.NextDouble() * 0.24);

            profiles[i] = new ArmProfile(
                i * step + angleJitter,
                twist,
                lengthFactor,
                widthFactor,
                waveAmp,
                waveFreq,
                wavePhase,
                spurStart,
                spurOffset);
        }

        return profiles;
    }

    private List<WorldEntityRecord> GenerateSpiralStars(ArmProfile[] arms)
    {
        var sg = _config.SpiralGalaxy;
        var minDist = Math.Max(25_000L, _config.StarGeneration.MinDistanceBetweenStars);
        var coreMinDist = Math.Max(25_000L, (minDist * 75) / 100);
        var grid = new Dictionary<(long, long), List<(long X, long Y)>>();
        var stars = new List<WorldEntityRecord>(sg.CoreStars + sg.ArmStars + sg.BridgeStars);
        var rng = new System.Random(_config.Seed ^ 0xABCD);

        bool TryAddStar(long x, long y, long requiredDist)
        {
            if (!InBounds(x, y)) return false;
            if (!IsFarFromGrid(grid, x, y, minDist, requiredDist * requiredDist)) return false;
            stars.Add(Make("Star", "SYS", x, y));
            AddToGrid(grid, x, y, minDist);
            return true;
        }

        // 1. Объёмное галактическое ядро (чуть вытянутая перемычка/бар + мягкий спад)
        var barAngle = rng.NextDouble() * Math.PI;
        var corePlaced = 0;
        for (var i = 0; i < sg.CoreStars * 8 && corePlaced < sg.CoreStars; i++)
        {
            var u = rng.NextDouble();
            var r = sg.CoreRadius * Math.Pow(u, 0.65);
            var theta = rng.NextDouble() * Math.PI * 2.0;
            // Лёгкая эллиптичность ядра (бар)
            var lx = Math.Cos(theta) * r * 1.18;
            var ly = Math.Sin(theta) * r * 0.84;
            var x = (long)(lx * Math.Cos(barAngle) - ly * Math.Sin(barAngle));
            var y = (long)(lx * Math.Sin(barAngle) + ly * Math.Cos(barAngle));
            if (TryAddStar(x, y, coreMinDist)) corePlaced++;
        }

        // 2. Асимметричные объёмные рукава со шпорами и рассеянным гало
        var placedArms = 0;
        for (var i = 0; i < sg.ArmStars * 10 && placedArms < sg.ArmStars; i++)
        {
            var arm = arms[rng.Next(arms.Length)];
            var maxR = sg.Radius * arm.LengthFactor;
            var t = Math.Pow(rng.NextDouble(), 0.90);
            var r = sg.CoreRadius * 0.85 + (maxR - sg.CoreRadius * 0.85) * t;
            var baseTheta = ArmAngle(arm, r, sg);

            // 18% звёзд рукава уходят в боковую шпору-ответвление
            var isSpur = t > arm.SpurStartFrac && rng.NextDouble() < 0.18;
            if (isSpur)
            {
                var spurProgress = (t - arm.SpurStartFrac) / Math.Max(0.05, 1.0 - arm.SpurStartFrac);
                baseTheta += arm.SpurAngleOffset * Math.Min(1.0, spurProgress * 1.4);
            }

            // Мягкое рассеяние: 75% в теле рукава, 25% в более широком «гало» вокруг рукава
            var haloMult = rng.NextDouble() < 0.25 ? 1.85 : 1.0;
            var spread = (rng.NextDouble() + rng.NextDouble() + rng.NextDouble() - 1.5) / 1.5;
            var widthAtR = sg.ArmWidthBase * arm.WidthFactor * haloMult * (0.65 + 0.85 * (r / sg.Radius));
            var perpAngle = baseTheta + Math.PI / 2.0;

            var x = (long)(Math.Cos(baseTheta) * r + Math.Cos(perpAngle) * spread * widthAtR);
            var y = (long)(Math.Sin(baseTheta) * r + Math.Sin(perpAngle) * spread * widthAtR);

            if (TryAddStar(x, y, minDist)) placedArms++;
        }

        // 3. «Звёзды-мосты» в межрукавных войдах (цепочки-перемычки + редкие одиночки)
        var bridgeChains = Math.Max(8, arms.Length * 3);
        var starsPerChain = Math.Max(8, (sg.BridgeStars * 2) / (3 * bridgeChains));
        var placedBridges = 0;

        for (var c = 0; c < bridgeChains && placedBridges < sg.BridgeStars; c++)
        {
            var armA = arms[c % arms.Length];
            var armB = arms[(c + 1) % arms.Length];
            var maxBridgeR = sg.Radius * Math.Min(armA.LengthFactor, armB.LengthFactor);
            var r = sg.CoreRadius * 1.45 + (maxBridgeR - sg.CoreRadius * 1.7) * ((c + 0.4 + rng.NextDouble() * 0.2) / bridgeChains);
            var thetaA = ArmAngle(armA, r, sg);
            var thetaB = ArmAngle(armB, r, sg);
            while (thetaB <= thetaA) thetaB += Math.PI * 2.0;

            for (var s = 1; s <= starsPerChain && placedBridges < sg.BridgeStars; s++)
            {
                var frac = (double)s / (starsPerChain + 1);
                var theta = thetaA + (thetaB - thetaA) * frac + (rng.NextDouble() - 0.5) * 0.06;
                var rr = r + (rng.NextDouble() - 0.5) * 140_000.0;
                if (TryAddStar((long)(Math.Cos(theta) * rr), (long)(Math.Sin(theta) * rr), minDist))
                    placedBridges++;
            }
        }

        // Редкие одиночные звёзды-мосты в глубоких войдах
        for (var i = 0; i < (sg.BridgeStars - placedBridges) * 10 && placedBridges < sg.BridgeStars; i++)
        {
            var r = sg.CoreRadius + rng.NextDouble() * (sg.Radius - sg.CoreRadius);
            var theta = rng.NextDouble() * Math.PI * 2.0;
            if (TryAddStar((long)(Math.Cos(theta) * r), (long)(Math.Sin(theta) * r), minDist))
                placedBridges++;
        }

        return stars;
    }

    private static double ArmAngle(ArmProfile arm, double r, GenesisConfig.SpiralGalaxyConfig sg)
    {
        var normR = r / Math.Max(1.0, sg.Radius);
        var spiral = arm.BaseAngle + arm.Twist * Math.Log(1.0 + r / Math.Max(1.0, sg.CoreRadius));
        var wave = arm.WaveAmp * Math.Sin(normR * Math.PI * arm.WaveFreq + arm.WavePhase);
        return spiral + wave;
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
            var targetRadius = _config.SpiralGalaxy.Radius * 4 / 10;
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
