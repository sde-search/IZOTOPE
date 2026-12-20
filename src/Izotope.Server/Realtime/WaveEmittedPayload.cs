using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события radar.wave.emitted.</summary>
public sealed record WaveEmittedPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("waveId")]
    public long WaveId { get; init; }

    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("originGlyph")]
    public required string OriginGlyph { get; init; }

    [JsonPropertyName("angleStart")]
    public int AngleStart { get; init; }

    [JsonPropertyName("angleEnd")]
    public int AngleEnd { get; init; }

    [JsonPropertyName("sectorWidth")]
    public int SectorWidth { get; init; }

    [JsonPropertyName("speed")]
    public long Speed { get; init; }

    [JsonPropertyName("maxRadius")]
    public long MaxRadius { get; init; }

    [JsonPropertyName("currentRadius")]
    public long CurrentRadius { get; init; }

    [JsonPropertyName("turn")]
    public long Turn { get; init; }
}
