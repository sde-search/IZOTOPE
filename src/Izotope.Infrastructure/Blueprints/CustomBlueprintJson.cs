using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Infrastructure.Blueprints;

/// <summary>
/// JSON графа лабораторного чертежа. Имя и категория живут в колонках таблицы.
/// Масса ячейки пишется строкой; старые графы без mass читаются как 0 и требуют пересоздания.
/// Связи старых файлов не читаются и игнорируются.
/// </summary>
public static class CustomBlueprintJson
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new UInt128StringJsonConverter() },
    };

    public static string Serialize(BlueprintGraph graph) =>
        JsonSerializer.Serialize(new GraphBody
        {
            Nodes = graph.Nodes.ToList(),
            Properties = graph.Properties.ToList(),
            Roles = graph.Roles.ToList(),
        }, Json);

    public static BlueprintGraph? Deserialize(string displayName, string graphJson)
    {
        var body = JsonSerializer.Deserialize<GraphBody>(graphJson, Json);
        if (body?.Nodes == null)
            return null;

        return new BlueprintGraph
        {
            Name = displayName,
            Nodes = body.Nodes,
            Properties = body.Properties ?? [],
            Roles = body.Roles ?? [],
        };
    }

    private sealed class GraphBody
    {
        public List<BlueprintGraphNode> Nodes { get; set; } = [];
        public List<BlueprintPropertyUse>? Properties { get; set; }
        public List<string>? Roles { get; set; }
    }
}
