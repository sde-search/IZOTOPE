using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события entity.lifecycle (создание/удаление сущности).</summary>
public sealed record LifecyclePayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("action")]
    public required string Action { get; init; }

    [JsonPropertyName("turn")]
    public long Turn { get; init; }

    [JsonPropertyName("blueprintId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BlueprintId { get; init; }

    [JsonPropertyName("category")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Category { get; init; }

    [JsonPropertyName("displayName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; init; }

    [JsonPropertyName("parentEntityId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ParentEntityId { get; init; }

    [JsonPropertyName("controllerPlayerId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ControllerPlayerId { get; init; }
}
