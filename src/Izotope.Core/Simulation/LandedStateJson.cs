using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Izotope.Core.Simulation;

/// <summary>Чтение и запись компонента state["landed"] ({ planetId }) с сохранением остальных ключей state.</summary>
public static class LandedStateJson
{
    public const string StateKey = "landed";
    public const string PlanetIdProperty = "planetId";

    public static bool TryRead(string? fullStateJson, out long? planetId)
    {
        planetId = null;
        if (string.IsNullOrWhiteSpace(fullStateJson))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(fullStateJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(StateKey, out var node)
                || node.ValueKind != JsonValueKind.Object
                || !node.TryGetProperty(PlanetIdProperty, out var value))
                return false;

            long parsed;
            if (value.ValueKind == JsonValueKind.Number)
            {
                if (!value.TryGetInt64(out parsed))
                    return false;
            }
            else if (value.ValueKind == JsonValueKind.String)
            {
                if (!long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    return false;
            }
            else
            {
                return false;
            }

            if (parsed <= 0)
                return false;
            planetId = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string WithLanded(string? fullStateJson, long planetId)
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
            [PlanetIdProperty] = planetId,
        };
        return root.ToJsonString();
    }
}
