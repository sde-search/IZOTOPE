using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события radar.waves.synced: актуальные собственные волны сущности.</summary>
public sealed record PolarWavesSyncedPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("serverUtc")]
    public DateTimeOffset ServerUtc { get; init; }

    [JsonPropertyName("anchorUtc")]
    public DateTimeOffset AnchorUtc { get; init; }

    [JsonPropertyName("waves")]
    public IReadOnlyList<PolarWaveDto> Waves { get; init; } = [];
}
