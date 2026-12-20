using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Пакет событий одного серверного тика для одной SignalR-группы.</summary>
public sealed record TickBundleEnvelope
{
    [JsonPropertyName("turn")]
    public long Turn { get; init; }

    [JsonPropertyName("serverUtc")]
    public DateTimeOffset ServerUtc { get; init; }

    [JsonPropertyName("nextTickUtc")]
    public DateTimeOffset? NextTickUtc { get; init; }

    [JsonPropertyName("tickDurationMs")]
    public long TickDurationMs { get; init; }

    [JsonPropertyName("conservationBalanced")]
    public bool? ConservationBalanced { get; init; }

    [JsonPropertyName("events")]
    public required IReadOnlyList<RealtimeEventEnvelope> Events { get; init; }
}
