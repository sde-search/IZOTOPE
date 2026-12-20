using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Ответ RPC SubscribeEntityAsync.</summary>
public sealed record SubscribeResultDto
{
    [JsonPropertyName("subscribed")]
    public bool Subscribed { get; init; }

    [JsonPropertyName("currentSeq")]
    public long CurrentSeq { get; init; }

    [JsonPropertyName("resyncRequired")]
    public bool ResyncRequired { get; init; }

    [JsonPropertyName("missedEvents")]
    public IReadOnlyList<RealtimeEventEnvelope> MissedEvents { get; init; } = [];
}
