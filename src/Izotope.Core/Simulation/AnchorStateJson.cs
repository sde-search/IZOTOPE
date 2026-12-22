using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Izotope.Core.Simulation;

/// <summary>Чтение и запись компонента state["anchor"] с сохранением остальных ключей state.</summary>
public static class AnchorStateJson
{
    public const string StateKey = "anchor";

    public static bool TryRead(string? fullStateJson, out AnchorSpec? anchor)
    {
        anchor = null;
        if (string.IsNullOrWhiteSpace(fullStateJson))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(fullStateJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(StateKey, out var node)
                || node.ValueKind != JsonValueKind.Object)
                return false;

            if (!TryReadInt64(node, "entityId", out var entityId)
                || !TryReadInt64(node, "dx", out var dx)
                || !TryReadInt64(node, "dy", out var dy))
                return false;

            var parsed = new AnchorSpec(entityId, dx, dy);
            if (!parsed.IsValid)
                return false;

            anchor = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string WithAnchor(string? fullStateJson, AnchorSpec anchor)
    {
        JsonObject root;
        try
        {
            root = string.IsNullOrWhiteSpace(fullStateJson)
                ? new JsonObject()
                : JsonNode.Parse(fullStateJson) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            root = new JsonObject();
        }

        root[StateKey] = new JsonObject
        {
            ["entityId"] = anchor.EntityId,
            ["dx"] = anchor.Dx,
            ["dy"] = anchor.Dy,
        };
        return root.ToJsonString();
    }

    private static bool TryReadInt64(JsonElement parent, string name, out long value)
    {
        value = 0;
        if (!parent.TryGetProperty(name, out var el))
            return false;
        return el.ValueKind switch
        {
            JsonValueKind.Number => el.TryGetInt64(out value),
            JsonValueKind.String => long.TryParse(
                el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value),
            _ => false,
        };
    }
}
