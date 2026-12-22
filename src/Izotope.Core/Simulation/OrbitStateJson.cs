using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Izotope.Core.Simulation;

/// <summary>Чтение и запись компонента state["orbit"] с сохранением остальных ключей state.</summary>
public static class OrbitStateJson
{
    public const string StateKey = "orbit";

    public static bool TryRead(string? fullStateJson, out OrbitSpec? orbit)
    {
        orbit = null;
        if (string.IsNullOrWhiteSpace(fullStateJson))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(fullStateJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(StateKey, out var node)
                || node.ValueKind != JsonValueKind.Object)
                return false;

            if (!TryReadInt64(node, "starId", out var starId)
                || !TryReadInt64(node, "radius", out var radius)
                || !TryReadInt64(node, "periodTurns", out var periodTurns)
                || !TryReadInt32(node, "phasePermille", out var phasePermille)
                || !TryReadInt64(node, "epochTurn", out var epochTurn))
                return false;

            var parsed = new OrbitSpec
            {
                StarId = starId,
                Radius = radius,
                PeriodTurns = periodTurns,
                PhasePermille = phasePermille,
                EpochTurn = epochTurn,
            };
            if (!parsed.IsValid)
                return false;

            orbit = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string WithOrbit(string? fullStateJson, OrbitSpec orbit)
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
            ["starId"] = orbit.StarId,
            ["radius"] = orbit.Radius,
            ["periodTurns"] = orbit.PeriodTurns,
            ["phasePermille"] = orbit.PhasePermille,
            ["epochTurn"] = orbit.EpochTurn,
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

    private static bool TryReadInt32(JsonElement parent, string name, out int value)
    {
        value = 0;
        if (!parent.TryGetProperty(name, out var el))
            return false;
        return el.ValueKind switch
        {
            JsonValueKind.Number => el.TryGetInt32(out value),
            JsonValueKind.String => int.TryParse(
                el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value),
            _ => false,
        };
    }
}
