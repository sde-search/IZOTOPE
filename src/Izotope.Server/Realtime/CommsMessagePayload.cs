using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события comms.message.received (физический чат).</summary>
public sealed record CommsMessagePayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("fromBearingDeg")]
    public int FromBearingDeg { get; init; }

    [JsonPropertyName("originGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginGlyph { get; init; }

    [JsonPropertyName("message")]
    public required string Message { get; init; }

    [JsonPropertyName("turn")]
    public long Turn { get; init; }
}
