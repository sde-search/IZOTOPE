using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Активное сканирование наблюдателя: волна impulse и/или недоставленные эхо (без координат).</summary>
public sealed record PolarActiveScanDto
{
    [JsonPropertyName("active")]
    public bool Active { get; init; }

    [JsonPropertyName("waveId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? WaveId { get; init; }

    [JsonPropertyName("kind")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; init; }

    [JsonPropertyName("angleStart")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AngleStart { get; init; }

    [JsonPropertyName("angleEnd")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AngleEnd { get; init; }

    [JsonPropertyName("currentRadius")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CurrentRadius { get; init; }

    [JsonPropertyName("maxRadius")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? MaxRadius { get; init; }

    [JsonPropertyName("expiresAtUtc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ExpiresAtUtc { get; init; }

    [JsonPropertyName("pendingEchoes")]
    public int PendingEchoes { get; init; }
}
