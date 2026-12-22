using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Izotope.Core.Mechanics.Civilization;

/// <summary>
/// JSON-состояние NPC-цивилизации в world_entities.state и отметка принадлежности планеты.
/// Строго целочисленно, детерминированный порядок ключей.
/// </summary>
// Issue #83: ключи state "civilization" и "civilizationOwner" (NPC-1).
public static class CivilizationStateJson
{
    // Issue #83: state-ключи цивилизации и принадлежности планеты.
    public const string StateKey = "civilization";
    public const string OwnerKey = "civilizationOwner";
    public const string KindSpace = "space";
    public const string KindPlanet = "planet";

    // Issue #83: начальное состояние цивилизации (kind, hostEntityId, stage, biotype, createdTurn, lastTickTurn).
    public static string Create(string kind, long hostEntityId, long createdTurn = 0)
    {
        ValidateKind(kind);
        var root = new JsonObject
        {
            [StateKey] = new JsonObject
            {
                ["kind"] = kind,
                ["hostEntityId"] = hostEntityId.ToString(CultureInfo.InvariantCulture),
                ["stage"] = "settlement",
                ["biotype"] = "",
                ["createdTurn"] = createdTurn,
                ["lastTickTurn"] = 0,
            },
        };
        return root.ToJsonString();
    }

    // Issue #83: отметка owner-цивилизации на планете с сохранением прежних ключей state.
    public static string MarkOwner(string? stateJson, string kind, long civilizationEntityId)
    {
        ValidateKind(kind);
        var root = ParseObject(stateJson);
        root[OwnerKey] = new JsonObject
        {
            ["civilizationEntityId"] = civilizationEntityId.ToString(CultureInfo.InvariantCulture),
            ["kind"] = kind,
        };
        return root.ToJsonString();
    }

    private static JsonObject ParseObject(string? stateJson)
    {
        if (string.IsNullOrWhiteSpace(stateJson))
            return new JsonObject();

        try
        {
            return JsonNode.Parse(stateJson) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private static void ValidateKind(string kind)
    {
        if (!string.Equals(kind, KindSpace, StringComparison.Ordinal)
            && !string.Equals(kind, KindPlanet, StringComparison.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown civilization kind");
    }
}
