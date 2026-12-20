using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Результат поиска пропущенных событий stream в кольцевом буфере.</summary>
public sealed record HistoryLookupResult(
    [property: JsonPropertyName("currentSeq")] long CurrentSeq,
    [property: JsonPropertyName("resyncRequired")] bool ResyncRequired,
    [property: JsonPropertyName("missedEvents")] IReadOnlyList<RealtimeEventEnvelope> MissedEvents);
