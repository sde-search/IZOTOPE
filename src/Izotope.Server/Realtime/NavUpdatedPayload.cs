using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события entity.nav.updated (без сырых координат).</summary>
public sealed record NavUpdatedPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("currentGlyph")]
    public required string CurrentGlyph { get; init; }

    [JsonPropertyName("targetGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetGlyph { get; init; }

    [JsonPropertyName("courseMode")]
    public required string CourseMode { get; init; }

    [JsonPropertyName("inTransit")]
    public bool InTransit { get; init; }

    [JsonPropertyName("headingDeg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HeadingDeg { get; init; }

    [JsonPropertyName("remainingHours")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? RemainingHours { get; init; }

    [JsonPropertyName("remainingDistance")]
    public required string RemainingDistance { get; init; }

    [JsonPropertyName("speed")]
    public long Speed { get; init; }

    [JsonPropertyName("maxSpeed")]
    public long MaxSpeed { get; init; }

    [JsonPropertyName("estimatedHours")]
    public long EstimatedHours { get; init; }
}
