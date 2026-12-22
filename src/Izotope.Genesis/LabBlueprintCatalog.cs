using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Читает лабораторные чертежи звёзд и планет. Первый валидный чертёж категории
/// Star/Planet становится образцом для всех тел этого вида.
/// </summary>
public sealed class LabBlueprintCatalog
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public LabBlueprintEntry? Star { get; init; }
    public LabBlueprintEntry? Planet { get; init; }
    public IReadOnlyList<LabBlueprintEntry> Stars { get; init; } = [];
    public IReadOnlyList<LabBlueprintEntry> Planets { get; init; } = [];
    public IReadOnlyDictionary<string, LabBlueprintEntry> ById { get; init; } =
        new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal);

    /// <summary>Все lab-чертежи категории (Star/Planet — с fallback на старые одиночные поля).</summary>
    public IReadOnlyList<LabBlueprintEntry> AllByCategory(string category)
    {
        if (string.Equals(category, "Star", StringComparison.Ordinal))
            return Stars.Count > 0 ? Stars : Star != null ? [Star] : [];
        if (string.Equals(category, "Planet", StringComparison.Ordinal))
            return Planets.Count > 0 ? Planets : Planet != null ? [Planet] : [];
        return ById.Values
            .Where(entry => string.Equals(entry.Category, category, StringComparison.Ordinal))
            .OrderBy(entry => entry.BlueprintId, StringComparer.Ordinal)
            .ToList();
    }

    public LabBlueprintEntry? Find(string? blueprintId)
    {
        if (blueprintId == null)
            return null;
        if (ById.TryGetValue(blueprintId, out var entry))
            return entry;
        if (Star?.BlueprintId == blueprintId)
            return Star;
        if (Planet?.BlueprintId == blueprintId)
            return Planet;
        return null;
    }

    public LabBlueprintEntry? ForTemplate(string templateName) => templateName switch
    {
        EntityTemplates.Star => Star,
        EntityTemplates.RockyPlanet or EntityTemplates.GasPlanet => Planet,
        _ => null,
    };

    /// <summary>Чертежи с ролью (необязательно ограничение категории).</summary>
    public IReadOnlyList<LabBlueprintEntry> FindByRole(string? role, string? category = null)
    {
        if (string.IsNullOrWhiteSpace(role))
            return [];
        return ById.Values
            .Where(entry => entry.Graph.Roles.Contains(role, StringComparer.Ordinal))
            .Where(entry => category == null || string.Equals(entry.Category, category, StringComparison.Ordinal))
            .GroupBy(entry => entry.BlueprintId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
    }

    public static LabBlueprintCatalog Load(string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("IZOTOPE_LAB_BLUEPRINTS");
        path = string.IsNullOrWhiteSpace(path) ? DefaultPath() : path;
        if (!File.Exists(path))
            return new LabBlueprintCatalog();

        try
        {
            var rows = JsonSerializer.Deserialize<List<StoredCustomBlueprint>>(File.ReadAllText(path), Json) ?? [];
            LabBlueprintEntry? star = null;
            LabBlueprintEntry? planet = null;
            var stars = new List<LabBlueprintEntry>();
            var planets = new List<LabBlueprintEntry>();
            var byId = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                BlueprintGraph? graph;
                try
                {
                    graph = CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (graph == null || BlueprintGraphRules.Validate(graph, row.Category).Count > 0)
                    continue;

                var entry = new LabBlueprintEntry
                {
                    BlueprintId = row.BlueprintId,
                    Category = row.Category,
                    Graph = graph,
                };
                byId[row.BlueprintId] = entry;
                if (row.Category == "Star")
                {
                    stars.Add(entry);
                    star ??= entry;
                }
                else if (row.Category == "Planet")
                {
                    planets.Add(entry);
                    planet ??= entry;
                }
            }

            return new LabBlueprintCatalog
            {
                Star = star,
                Planet = planet,
                Stars = stars,
                Planets = planets,
                ById = byId,
            };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new LabBlueprintCatalog();
        }
    }

    /// <summary>Раскладывает массу шаблона по весам ячеек; сумма строго равна totalMass.</summary>
    public static IReadOnlyDictionary<LedgerId, UInt128> Compose(
        BlueprintGraph graph,
        UInt128 totalMass,
        ulong worldSeed = 0,
        ulong entityId = 0,
        string blueprintId = "")
    {
        var weights = graph.Nodes
            .Select(node => (
                new LedgerId(ResolveLedgerId(node, worldSeed, entityId, blueprintId)),
                MassFor(node, worldSeed, entityId, blueprintId)))
            .ToList();
        return IntegerShareDistributor.DistributeExact(totalMass, weights);
    }

    /// <summary>
    /// Итоговое вещество ячейки для конкретного экземпляра: базовый LedgerId или
    /// выбор RandomSubstance по seed `(мир, сущность, чертёж, ячейка, "substance")`.
    /// </summary>
    public static uint ResolveLedgerId(
        BlueprintGraphNode node,
        ulong worldSeed,
        ulong entityId,
        string blueprintId)
    {
        if (node.RandomSubstance == null)
            return node.LedgerId;
        var context = new RandomContext
        {
            WorldSeed = worldSeed,
            EntityId = entityId,
            BlueprintId = blueprintId,
        };
        return BlueprintGraphRules.ResolveLedgerId(node, context.SeedFor("substance", node.Id));
    }

    private static UInt128 MassFor(
        BlueprintGraphNode node,
        ulong worldSeed,
        ulong entityId,
        string blueprintId)
    {
        if (node.Mass > UInt128.Zero || node.RandomMass == null)
            return node.Mass;
        var context = new RandomContext
        {
            WorldSeed = worldSeed,
            EntityId = entityId,
            BlueprintId = blueprintId,
        };
        return Randomizer.Roll(node.RandomMass, context.SeedFor("mass", node.Id));
    }

    /// <summary>
    /// Раскладывает массу по ячейкам и выравнивает количества по партиям рецептов,
    /// чтобы синтез не терял остаток и сумма слотов точно равнялась totalMass.
    /// </summary>
    public static IReadOnlyDictionary<LedgerId, UInt128> ComposeAligned(
        BlueprintGraph graph,
        UInt128 totalMass,
        ulong worldSeed = 0,
        ulong entityId = 0,
        string blueprintId = "")
    {
        var exact = Compose(graph, totalMass, worldSeed, entityId, blueprintId);
        if (exact.Count == 0)
            return exact;

        var batches = exact.Keys.ToDictionary(
            substance => substance,
            substance => RecipeRegistry.GetExactBatch(substance).BatchSize);
        var aligned = new Dictionary<LedgerId, UInt128>();
        var allocated = UInt128.Zero;
        foreach (var (substance, amount) in exact)
        {
            var batch = batches[substance];
            var part = amount - amount % batch;
            aligned[substance] = part;
            allocated += part;
        }

        var remainder = totalMass - allocated;
        if (remainder == UInt128.Zero)
            return aligned;
        if (remainder > (UInt128)int.MaxValue)
            return exact;

        var coins = batches.Values.Distinct().OrderByDescending(value => value).ToList();
        if (coins.Any(coin => coin > (UInt128)int.MaxValue))
            return exact;

        var target = (int)remainder;
        var reachable = new bool[target + 1];
        var choice = new int[target + 1];
        reachable[0] = true;
        for (var coinIndex = 0; coinIndex < coins.Count; coinIndex++)
        {
            var coin = (int)coins[coinIndex];
            for (var sum = coin; sum <= target; sum++)
            {
                if (reachable[sum] || !reachable[sum - coin])
                    continue;
                reachable[sum] = true;
                choice[sum] = coinIndex;
            }
        }

        if (!reachable[target])
            return exact;

        var counts = new int[coins.Count];
        var cursor = target;
        while (cursor > 0)
        {
            var coinIndex = choice[cursor];
            counts[coinIndex]++;
            cursor -= (int)coins[coinIndex];
        }

        for (var coinIndex = 0; coinIndex < coins.Count; coinIndex++)
        {
            var batch = coins[coinIndex];
            var extra = (UInt128)counts[coinIndex] * batch;
            if (extra == UInt128.Zero)
                continue;
            var receiver = aligned
                .Where(pair => batches[pair.Key] == batch)
                .OrderByDescending(pair => pair.Value)
                .Select(pair => pair.Key)
                .First();
            aligned[receiver] += extra;
        }

        return aligned;
    }

    public static string DefaultPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Izotope.Server", "Data", "lab_blueprints.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        return Path.GetFullPath(Path.Combine("src", "Izotope.Server", "Data", "lab_blueprints.json"));
    }
}
