using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Storage;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Публичные сброшенные контейнеры: единственный признак — state["cargo.container"].public=true
/// у ShipModule. Осиротевший/нейтральный ShipModule без явного маркера не публичен.
/// </summary>
public static class ContainerAccessRules
{
    public const string StateKey = "cargo.container";
    public const long DefaultInteractionRadius = 5_000;

    public static bool IsPublicContainer(string templateName, string? stateJson)
    {
        if (!string.Equals(templateName, EntityTemplates.ShipModule, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(stateJson))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(stateJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(StateKey, out var container)
                || container.ValueKind != JsonValueKind.Object
                || !container.TryGetProperty("public", out var isPublic))
                return false;
            return isPublic.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool IsPublicContainer(WorldEntityRecord? record) =>
        record != null && IsPublicContainer(record.TemplateName, record.State);

    public static string SerializePublicState(long jettisonedByPlayerId, long jettisonedTurn) =>
        JsonSerializer.Serialize(new
        {
            @public = true,
            jettisonedBy = jettisonedByPlayerId,
            jettisonedTurn,
        });
}
