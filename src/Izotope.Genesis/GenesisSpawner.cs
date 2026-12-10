using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Naming;

namespace Izotope.Genesis;

/// <summary>Результат рождения экземпляров из spawn: тела, стартовый корабль и массы.</summary>
public sealed class GenesisSpawnResult
{
    public required List<WorldEntityRecord> Bodies { get; init; }
    public required WorldEntityRecord Ship { get; init; }
    public required Dictionary<ulong, UInt128> TargetMasses { get; init; }
}

/// <summary>
/// Создаёт экземпляры lab-чертежей по списку spawn. Размещение определяет только
/// координаты: спираль, орбита звезды или случайная точка около центра.
/// </summary>
public static class GenesisSpawner
{
    public static GenesisSpawnResult Spawn(
        GenesisConfig config,
        LabBlueprintCatalog catalog,
        EntityCoordinateGenerator? generator = null)
    {
        var legacy = (generator ?? new EntityCoordinateGenerator(config)).Generate();
        var rng = new Random(config.Seed ^ 0x5A17);
        var bodies = new List<WorldEntityRecord>();
        var stars = new List<WorldEntityRecord>();
        var targetMasses = new Dictionary<ulong, UInt128>();

        var nextId = Math.Max(
            legacy.Ship.Id,
            legacy.Planets.Select(p => p.Id).DefaultIfEmpty(legacy.Ship.Id).Max()) + 1;

        foreach (var spawn in config.Spawn)
        {
            if (spawn.Count <= 0)
                continue;
            if (string.IsNullOrWhiteSpace(spawn.BlueprintId))
                throw new InvalidOperationException("spawn: пустой blueprintId.");

            var entry = catalog.Find(spawn.BlueprintId);
            var isShip = spawn.BlueprintId == BlueprintRegistry.ShipStarterId;
            if (entry == null && !isShip)
                throw new InvalidOperationException($"spawn: чертёж '{spawn.BlueprintId}' не найден.");

            var category = entry?.Category ?? "Ship";
            var template = category switch
            {
                "Star" => EntityTemplates.Star,
                "Planet" => EntityTemplates.Planet,
                "Ship" => EntityTemplates.Ship,
                _ => EntityTemplates.Custom,
            };
            var propertyIds = entry?.Graph.Properties.Select(use => use.PropertyId).ToList() ?? [];
            var mass = UInt128.Parse(spawn.Mass);

            var starPositions = spawn.Placement == "star"
                ? SampleStars(legacy.Stars, spawn.Count)
                : [];

            for (var i = 0; i < spawn.Count; i++)
            {
                var id = nextId++;
                var (x, y) = ResolvePosition(
                    spawn.Placement, i, starPositions, stars, config, rng);
                long? parent = null;
                if (spawn.Placement == "planet")
                {
                    if (stars.Count == 0)
                        throw new InvalidOperationException("spawn: планета без звезды (placement planet).");
                    parent = stars[i % stars.Count].Id;
                }

                var record = new WorldEntityRecord
                {
                    Id = id,
                    TemplateName = template,
                    DisplayName = IdNameGenerator.Generate(id, NameKindFor(template)),
                    X = x,
                    Y = y,
                    SlotsJson = "{}",
                    ParentEntityId = parent,
                    BlueprintId = spawn.BlueprintId,
                    Properties = propertyIds,
                };
                bodies.Add(record);
                targetMasses[(ulong)id] = mass;
                if (template == EntityTemplates.Star)
                    stars.Add(record);
            }
        }

        var ship = new WorldEntityRecord
        {
            Id = legacy.Ship.Id,
            TemplateName = EntityTemplates.Ship,
            DisplayName = legacy.Ship.DisplayName,
            X = legacy.Ship.X,
            Y = legacy.Ship.Y,
            SlotsJson = "{}",
            BlueprintId = BlueprintRegistry.ShipStarterId,
            Properties = [],
        };
        targetMasses[(ulong)ship.Id] = BlueprintValidator.FlattenTotalMaterials(
            StarterShipBlueprintFactory.CreateStarterShip())
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);

        return new GenesisSpawnResult
        {
            Bodies = bodies,
            Ship = ship,
            TargetMasses = targetMasses,
        };
    }

    private static (long X, long Y) ResolvePosition(
        string placement,
        int index,
        IReadOnlyList<(long X, long Y)> starPositions,
        IReadOnlyList<WorldEntityRecord> stars,
        GenesisConfig config,
        Random rng)
    {
        switch (placement)
        {
            case "star":
                if (starPositions.Count == 0)
                    throw new InvalidOperationException("spawn: пустой список координат звёзд.");
                return starPositions[index % starPositions.Count];

            case "planet":
                if (stars.Count == 0)
                    throw new InvalidOperationException("spawn: планета без звезды (placement planet).");
                var star = stars[index % stars.Count];
                var pc = config.PlanetGeneration;
                var radius = pc.MinOrbitRadius + rng.NextInt64(pc.MaxOrbitRadius - pc.MinOrbitRadius + 1);
                var angle = rng.NextDouble() * Math.PI * 2.0;
                return (
                    Math.Clamp(star.X + (long)(Math.Cos(angle) * radius), config.World.MinX, config.World.MaxX),
                    Math.Clamp(star.Y + (long)(Math.Sin(angle) * radius), config.World.MinY, config.World.MaxY));

            default:
                var randomRadius = rng.NextInt64(config.PlayerShip.SpawnRadius + 1);
                var randomAngle = rng.NextDouble() * Math.PI * 2.0;
                return (
                    Math.Clamp((long)(Math.Cos(randomAngle) * randomRadius), config.World.MinX, config.World.MaxX),
                    Math.Clamp((long)(Math.Sin(randomAngle) * randomRadius), config.World.MinY, config.World.MaxY));
        }
    }

    private static List<(long X, long Y)> SampleStars(
        IReadOnlyList<WorldEntityRecord> stars,
        int count)
    {
        var result = new List<(long X, long Y)>(count);
        if (stars.Count == 0 || count <= 0)
            return result;
        for (var i = 0; i < count; i++)
        {
            var source = stars[(int)((long)i * stars.Count / count) % stars.Count];
            result.Add((source.X, source.Y));
        }

        return result;
    }

    private static NameKind NameKindFor(string template) => template switch
    {
        EntityTemplates.Star => NameKind.Star,
        EntityTemplates.Planet => NameKind.Planet,
        _ => NameKind.Player,
    };
}
