using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события entity.cargo.delta.</summary>
public sealed record CargoDeltaPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("capacity")]
    public required string Capacity { get; init; }

    [JsonPropertyName("used")]
    public required string Used { get; init; }

    [JsonPropertyName("overCapacity")]
    public bool OverCapacity { get; init; }

    [JsonPropertyName("changes")]
    public IReadOnlyList<CargoDeltaLine> Changes { get; init; } = [];
}
