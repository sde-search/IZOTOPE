using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>
/// Payload comms.message.received. Старые поля этапа 1 оставлены опциональными
/// для обратной совместимости; новые события заполняют bearingDeg/senderGlyph/receivedAtUtc.
/// </summary>
public sealed record CommsMessagePayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("bearingDeg")]
    public double BearingDeg { get; init; }

    [JsonPropertyName("senderGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SenderGlyph { get; init; }

    [JsonPropertyName("fromBearingDeg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FromBearingDeg { get; init; }

    [JsonPropertyName("originGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginGlyph { get; init; }

    [JsonPropertyName("message")]
    public required string Message { get; init; }

    [JsonPropertyName("receivedAtUtc")]
    public DateTimeOffset? ReceivedAtUtc { get; init; }

    [JsonPropertyName("turn")]
    public long Turn { get; init; }
}
