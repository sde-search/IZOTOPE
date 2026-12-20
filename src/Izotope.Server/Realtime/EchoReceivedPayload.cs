using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события radar.echo.received.</summary>
public sealed record EchoReceivedPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("playerId")]
    public required string PlayerId { get; init; }

    [JsonPropertyName("targetEntityId")]
    public required string TargetEntityId { get; init; }

    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }

    [JsonPropertyName("newDiscovery")]
    public bool NewDiscovery { get; init; }

    [JsonPropertyName("turn")]
    public long Turn { get; init; }
}
