using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Горячие суб-квантовые остатки одной сущности (RAM, чекпоинт в PostgreSQL).</summary>
public sealed class AccumulatorState
{
    [JsonPropertyName("distRem")]
    public long DistRemainder { get; set; }

    [JsonPropertyName("burnRem")]
    public long BurnRemainder { get; set; }

    [JsonPropertyName("harvestRem")]
    public long HarvestRemainder { get; set; }

    [JsonPropertyName("waveRem")]
    public long WaveRemainder { get; set; }

    [JsonPropertyName("progressRem")]
    public long ProgressRemainder { get; set; }

    [JsonPropertyName("elapsedSec")]
    public long ElapsedSeconds { get; set; }

    [JsonPropertyName("headingRemX")]
    public long HeadingRemX { get; set; }

    [JsonPropertyName("headingRemY")]
    public long HeadingRemY { get; set; }

    [JsonIgnore]
    public bool IsDirty { get; set; }
}
