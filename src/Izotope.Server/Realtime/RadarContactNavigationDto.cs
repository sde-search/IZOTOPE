using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Навигационный блок своей цели в карточке /api/radar/contact.</summary>
public sealed record RadarContactNavigationDto
{
    [JsonPropertyName("inTransit")]
    public bool InTransit { get; init; }

    [JsonPropertyName("courseMode")]
    public required string CourseMode { get; init; }

    [JsonPropertyName("targetGlyph")]
    public string? TargetGlyph { get; init; }

    [JsonPropertyName("headingDeg")]
    public int? HeadingDeg { get; init; }

    [JsonPropertyName("speed")]
    public long Speed { get; init; }

    [JsonPropertyName("maxSpeed")]
    public long MaxSpeed { get; init; }

    [JsonPropertyName("speedUnit")]
    public required string SpeedUnit { get; init; }

    [JsonPropertyName("remainingDistance")]
    public required string RemainingDistance { get; init; }

    [JsonPropertyName("estimatedArrivalUtc")]
    public DateTimeOffset? EstimatedArrivalUtc { get; init; }

    [JsonPropertyName("isDrifting")]
    public bool IsDrifting { get; init; }
}
