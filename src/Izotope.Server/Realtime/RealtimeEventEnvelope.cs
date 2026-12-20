using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Единый конверт Real-Time события, отправляемого через SignalR.</summary>
public sealed record RealtimeEventEnvelope
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("stream")]
    public required string Stream { get; init; }

    [JsonPropertyName("seq")]
    public long Seq { get; init; }

    [JsonPropertyName("turn")]
    public long Turn { get; init; }

    [JsonPropertyName("serverUtc")]
    public DateTimeOffset ServerUtc { get; init; }

    [JsonPropertyName("causationId")]
    public string? CausationId { get; init; }

    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("payload")]
    public required object Payload { get; init; }
}
