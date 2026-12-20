using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события entity.antenna.updated.</summary>
public sealed record AntennaUpdatedPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("mode")]
    public required string Mode { get; init; }

    [JsonPropertyName("offlineUntilTurn")]
    public long OfflineUntilTurn { get; init; }

    [JsonPropertyName("online")]
    public bool Online { get; init; }

    [JsonPropertyName("currentTurn")]
    public long CurrentTurn { get; init; }
}
