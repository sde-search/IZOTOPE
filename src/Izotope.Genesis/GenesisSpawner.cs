using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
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

            var wildcardCandidates = CategoryCandidates(catalog, spawn.BlueprintId);
            var isShip = spawn.BlueprintId == BlueprintRegistry.ShipStarterId;
            var entry = wildcardCandidates.Count == 0 ? catalog.Find(spawn.BlueprintId) : null;
            if (wildcardCandidates.Count == 0 && entry == null && !isShip)
                throw new InvalidOperationException($"spawn: чертёж '{spawn.BlueprintId}' не найден.");

            var mass = UInt128.Parse(spawn.Mass);
            var starPositions = spawn.Placement == "star"
                ? SampleStars(legacy.Stars, spawn.Count)
                : [];

            for (var i = 0; i < spawn.Count; i++)
            {
                var selected = wildcardCandidates.Count > 0
                    ? PickWeighted(wildcardCandidates, rng)
                    : entry;
                var category = selected?.Category ?? "Ship";
                var template = TemplateForCategory(category);
                var propertyIds = selected?.Graph.Properties
                    .Select(use => use.PropertyId)
                    .ToList() ?? [];
                var blueprintId = selected?.BlueprintId ?? spawn.BlueprintId;
                var id = nextId++;
                long? parent = null;
                OrbitSpec? orbit = null;
                long x;
                long y;
                if (spawn.Placement == "planet")
                {
                    if (stars.Count == 0)
                        throw new InvalidOperationException("spawn: планета без звезды (placement planet).");
                    var starIndex = i % stars.Count;
                    var star = stars[starIndex];
                    parent = star.Id;
                    orbit = CreateOrbit(config, spawn.Count, i, star, starIndex, stars.Count);
                    (x, y) = OrbitMath.Position(star.X, star.Y, orbit, 0);
                }
                else
                {
                    (x, y) = ResolvePosition(spawn.Placement, i, starPositions, config, rng);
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
                    BlueprintId = blueprintId,
                    Properties = propertyIds,
                    State = orbit == null ? "{}" : OrbitStateJson.WithOrbit("{}", orbit),
                };
                bodies.Add(record);
                targetMasses[(ulong)id] = mass;
                if (template == EntityTemplates.Star)
                    stars.Add(record);
            }
        }

        var (ship, shipMass) = CreatePlayerShip(config, catalog, legacy.Ship);
        // Ставим корабль рядом с настоящей планетой, а не с планетой старого генератора:
        // иначе старт оказывается в пустоте в сотнях тысяч единиц от всего.
        ship = AnchorToPlanet(ship, bodies, config);
        targetMasses[(ulong)ship.Id] = shipMass;

        return new GenesisSpawnResult
        {
            Bodies = bodies,
            Ship = ship,
            TargetMasses = targetMasses,
        };
    }

    private const string CategoryPrefix = "category:";

    /// <summary>`category:Star`/`category:Planet` — пул чертежей категории с весами редкости T1:T2:T3 = 1:3:6.</summary>
    private static IReadOnlyList<(LabBlueprintEntry Entry, int Weight)> CategoryCandidates(
        LabBlueprintCatalog catalog,
        string blueprintId)
    {
        if (!blueprintId.StartsWith(CategoryPrefix, StringComparison.Ordinal))
            return [];
        var category = blueprintId[CategoryPrefix.Length..].Trim();
        var pool = catalog.AllByCategory(category);
        if (pool.Count == 0)
            throw new InvalidOperationException($"spawn: нет lab-чертежей категории '{category}'.");
        return pool
            .Select(entry => (entry, Weight: TierWeight(entry)))
            .ToList();
    }

    private static int TierWeight(LabBlueprintEntry entry)
    {
        long sum = 0;
        var count = 0;
        foreach (var node in entry.Graph.Nodes)
        {
            if (node.RandomSubstance is { Options.Count: > 0 })
            {
                foreach (var option in node.RandomSubstance.Options)
                {
                    sum += SubstanceLedgers.GetTier(new LedgerId(option.LedgerId));
                    count++;
                }

                continue;
            }

            sum += SubstanceLedgers.GetTier(new LedgerId(node.LedgerId));
            count++;
        }

        if (count == 0)
            return 1;
        var averageTenths = sum * 10 / count;
        return averageTenths >= 25 ? 6 : averageTenths >= 15 ? 3 : 1;
    }

    private static LabBlueprintEntry PickWeighted(
        IReadOnlyList<(LabBlueprintEntry Entry, int Weight)> candidates,
        Random rng)
    {
        if (candidates.Count == 1)
            return candidates[0].Entry;
        var total = candidates.Sum(candidate => candidate.Weight);
        var pick = rng.Next(total);
        foreach (var candidate in candidates)
        {
            if (pick < candidate.Weight)
                return candidate.Entry;
            pick -= candidate.Weight;
        }

        return candidates[^1].Entry;
    }

    private static string TemplateForCategory(string category) => category switch
    {
        "Star" => EntityTemplates.Star,
        "Planet" => EntityTemplates.Planet,
        "Ship" => EntityTemplates.Ship,
        _ => EntityTemplates.Custom,
    };

    private static (WorldEntityRecord Ship, UInt128 Mass) CreatePlayerShip(
        GenesisConfig config,
        LabBlueprintCatalog catalog,
        WorldEntityRecord legacyShip)
    {
        var shipConfig = config.PlayerShip;
        var entry = ResolveShipBlueprint(shipConfig, catalog);
        if (entry == null)
        {
            var starter = StarterShipBlueprintFactory.CreateStarterShip();
            var starterMass = BlueprintValidator.FlattenTotalMaterials(starter)
                .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
            return (ShipRecord(legacyShip, BlueprintRegistry.ShipStarterId, []),
                ResolveMass(shipConfig.Mass, starterMass, "playerShip"));
        }

        if (!string.Equals(entry.Category, "Ship", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"playerShip: чертёж '{entry.BlueprintId}' категории {entry.Category}, нужен Ship.");
        }

        var validation = BlueprintGraphRules.Validate(entry.Graph, entry.Category);
        if (validation.Count > 0)
        {
            throw new InvalidOperationException(
                $"playerShip: чертёж '{entry.BlueprintId}' невалиден: {string.Join("; ", validation)}");
        }

        var graphMass = entry.Graph.Nodes
            .Aggregate(UInt128.Zero, (sum, node) => sum + node.Mass);
        var properties = entry.Graph.Properties
            .Select(use => use.PropertyId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return (ShipRecord(legacyShip, entry.BlueprintId, properties),
            ResolveMass(shipConfig.Mass, graphMass, "playerShip"));
    }

    /// <summary>Приоритет: явный blueprintId → роль (ровно один Ship) → null (стартер).</summary>
    private static LabBlueprintEntry? ResolveShipBlueprint(
        GenesisConfig.PlayerShipConfig shipConfig,
        LabBlueprintCatalog catalog)
    {
        if (!string.IsNullOrWhiteSpace(shipConfig.BlueprintId))
        {
            return catalog.Find(shipConfig.BlueprintId)
                ?? throw new InvalidOperationException(
                    $"playerShip: чертёж '{shipConfig.BlueprintId}' не найден или невалиден.");
        }

        if (string.IsNullOrWhiteSpace(shipConfig.Role))
            return null;

        var matches = catalog.FindByRole(shipConfig.Role, "Ship");
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException(
                $"playerShip: нет Ship-чертежа с ролью '{shipConfig.Role}'."),
            _ => throw new InvalidOperationException(
                $"playerShip: роль '{shipConfig.Role}' у {matches.Count} Ship-чертежей, нужен ровно один."),
        };
    }

    /// <summary>
    /// Сажает корабль в 2000 единиц от планеты среднего пояса (0.4 радиуса галактики),
    /// чтобы на старте был контакт. Позицию legacy-генератора не используем: его планеты
    /// не попадают в мир.
    /// </summary>
    private static WorldEntityRecord AnchorToPlanet(
        WorldEntityRecord ship,
        IReadOnlyList<WorldEntityRecord> bodies,
        GenesisConfig config)
    {
        WorldEntityRecord? anchor = null;
        var targetRadius = config.SpiralGalaxy.Radius * 4 / 10;
        var bestScore = long.MaxValue;
        foreach (var body in bodies)
        {
            if (body.TemplateName != EntityTemplates.Planet)
                continue;
            var d = (long)Math.Sqrt((double)body.X * body.X + (double)body.Y * body.Y);
            var score = Math.Abs(d - targetRadius);
            if (score >= bestScore)
                continue;
            bestScore = score;
            anchor = body;
        }

        if (anchor == null)
            return ship;

        return new WorldEntityRecord
        {
            Id = ship.Id,
            TemplateName = ship.TemplateName,
            DisplayName = ship.DisplayName,
            X = Math.Clamp(anchor.X - 2_000L, config.World.MinX, config.World.MaxX),
            Y = anchor.Y,
            SlotsJson = ship.SlotsJson,
            BlueprintId = ship.BlueprintId,
            Properties = ship.Properties,
            ParentEntityId = ship.ParentEntityId,
            ControllerPlayerId = ship.ControllerPlayerId,
        };
    }

    private static WorldEntityRecord ShipRecord(
        WorldEntityRecord legacyShip,
        string blueprintId,
        IReadOnlyList<string> properties) => new()
    {
        Id = legacyShip.Id,
        TemplateName = EntityTemplates.Ship,
        DisplayName = legacyShip.DisplayName,
        X = legacyShip.X,
        Y = legacyShip.Y,
        SlotsJson = "{}",
        BlueprintId = blueprintId,
        Properties = properties,
        ControllerPlayerId = legacyShip.ControllerPlayerId,
    };

    private static UInt128 ResolveMass(string? configured, UInt128 fallback, string scope)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (fallback == UInt128.Zero)
                throw new InvalidOperationException($"{scope}: масса не задана и чертёж пуст.");
            return fallback;
        }

        if (!UInt128.TryParse(configured, out var mass) || mass == UInt128.Zero)
            throw new InvalidOperationException($"{scope}: масса должна быть положительным целым.");
        return mass;
    }

    private static (long X, long Y) ResolvePosition(
        string placement,
        int index,
        IReadOnlyList<(long X, long Y)> starPositions,
        GenesisConfig config,
        Random rng)
    {
        switch (placement)
        {
            case "star":
                if (starPositions.Count == 0)
                    throw new InvalidOperationException("spawn: пустой список координат звёзд.");
                return starPositions[index % starPositions.Count];

            default:
                var randomRadius = rng.NextInt64(config.PlayerShip.SpawnRadius + 1);
                var randomAngle = rng.NextDouble() * Math.PI * 2.0;
                return (
                    Math.Clamp((long)(Math.Cos(randomAngle) * randomRadius), config.World.MinX, config.World.MaxX),
                    Math.Clamp((long)(Math.Sin(randomAngle) * randomRadius), config.World.MinY, config.World.MaxY));
        }
    }

    /// <summary>
    /// Круговая орбита планеты: радиусы одной системы упорядочены и не пересекаются,
    /// фаза и период детерминированы seed мира, звездой и слотом планеты.
    /// </summary>
    private static OrbitSpec CreateOrbit(
        GenesisConfig config,
        int totalPlanets,
        int index,
        WorldEntityRecord star,
        int starIndex,
        int starCount)
    {
        var pc = config.PlanetGeneration;
        var starSlot = index / starCount;
        var planetsInStar = (totalPlanets - 1 - starIndex) / starCount + 1;
        var minR = Math.Max(1, pc.MinOrbitRadius);
        var maxR = Math.Max(minR, pc.MaxOrbitRadius);
        long radius;
        if (planetsInStar <= 1)
        {
            radius = minR + (maxR - minR) / 2;
        }
        else
        {
            var step = (maxR - minR) / (planetsInStar - 1);
            if (step < Math.Max(0, pc.MinDistanceBetweenPlanets))
            {
                throw new InvalidOperationException(
                    $"planetGeneration: {planetsInStar} планет не помещаются в радиусы "
                    + $"{minR}..{maxR} с зазором {pc.MinDistanceBetweenPlanets}.");
            }
            radius = minR + step * starSlot;
        }

        var minPeriod = Math.Max(1, pc.OrbitPeriodTurnsMin);
        var maxPeriod = Math.Max(minPeriod, pc.OrbitPeriodTurnsMax);
        var seed = unchecked((int)(
            config.Seed * 1_000_003L + starIndex * 97L + starSlot * 7_919L + (long)index * 31L));
        var rng = new Random(seed);
        var period = maxPeriod == long.MaxValue
            ? rng.NextInt64(minPeriod, maxPeriod)
            : rng.NextInt64(minPeriod, maxPeriod + 1);
        var phase = rng.Next(1000);
        return new OrbitSpec
        {
            StarId = star.Id,
            Radius = radius,
            PeriodTurns = period,
            PhasePermille = phase,
            EpochTurn = 0,
        };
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
