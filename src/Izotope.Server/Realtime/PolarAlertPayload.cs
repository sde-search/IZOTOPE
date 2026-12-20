using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события radar.alert.received (чужой импульс накрыл слушающий корабль).</summary>
public sealed record PolarAlertPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("bearingDeg")]
    public double BearingDeg { get; init; }

    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "scan_alert";

    [JsonPropertyName("originGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginGlyph { get; init; }

    [JsonPropertyName("detectedAtUtc")]
    public DateTimeOffset DetectedAtUtc { get; init; }
}
