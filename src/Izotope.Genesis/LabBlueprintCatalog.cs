using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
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
    public IReadOnlyDictionary<string, LabBlueprintEntry> ById { get; init; } =
        new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal);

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
                    star ??= entry;
                else if (row.Category == "Planet")
                    planet ??= entry;
            }

            return new LabBlueprintCatalog { Star = star, Planet = planet, ById = byId };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new LabBlueprintCatalog();
        }
    }

    /// <summary>Раскладывает массу шаблона по весам ячеек; сумма строго равна totalMass.</summary>
    public static IReadOnlyDictionary<LedgerId, UInt128> Compose(BlueprintGraph graph, UInt128 totalMass)
    {
        var weights = graph.Nodes
            .Select(node => (new LedgerId(node.LedgerId), node.Mass))
            .ToList();
        return IntegerShareDistributor.DistributeExact(totalMass, weights);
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
