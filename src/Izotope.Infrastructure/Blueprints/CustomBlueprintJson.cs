using System.Text.Json;
using Izotope.Core.Blueprints;

namespace Izotope.Infrastructure.Blueprints;

/// <summary>
/// JSON графа лабораторного чертежа. Имя и категория живут в колонках таблицы.
/// </summary>
public static class CustomBlueprintJson
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static string Serialize(BlueprintGraph graph) =>
        JsonSerializer.Serialize(new GraphBody
        {
            Nodes = graph.Nodes.ToList(),
            Links = graph.Links.ToList(),
            Properties = graph.Properties.ToList(),
        }, Json);

    public static BlueprintGraph? Deserialize(string displayName, string graphJson)
    {
        var body = JsonSerializer.Deserialize<GraphBody>(graphJson, Json);
        if (body?.Nodes == null || body.Links == null)
            return null;

        return new BlueprintGraph
        {
            Name = displayName,
            Nodes = body.Nodes,
            Links = body.Links,
            Properties = body.Properties ?? [],
        };
    }

    private sealed class GraphBody
    {
        public List<BlueprintGraphNode> Nodes { get; set; } = [];
        public List<BlueprintGraphLink> Links { get; set; } = [];
        public List<BlueprintPropertyUse>? Properties { get; set; }
    }
}
