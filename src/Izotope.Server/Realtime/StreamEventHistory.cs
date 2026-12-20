using System.Collections.Concurrent;

namespace Izotope.Server.Realtime;

/// <summary>Кольцевой буфер последних 200 событий на каждый stream (догонка при реконнекте).</summary>
public sealed class StreamEventHistory
{
    public const int Capacity = 200;
    private readonly ConcurrentDictionary<string, StreamState> _streams = new();

    public void Append(RealtimeEventEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (envelope.Seq <= 0 || string.IsNullOrWhiteSpace(envelope.Stream))
            return;

        var state = _streams.GetOrAdd(envelope.Stream, _ => new StreamState());
        lock (state.Sync)
        {
            if (state.Items.Count > 0 && envelope.Seq <= state.LastSeq)
                return;

            state.Items.Add(envelope);
            state.LastSeq = envelope.Seq;
            while (state.Items.Count > Capacity)
                state.Items.RemoveAt(0);
        }
    }

    public long CurrentSeq(string stream)
    {
        if (string.IsNullOrWhiteSpace(stream) || !_streams.TryGetValue(stream, out var state))
            return 0;

        lock (state.Sync)
            return state.LastSeq;
    }

    public IReadOnlyList<RealtimeEventEnvelope> Snapshot(string stream)
    {
        if (string.IsNullOrWhiteSpace(stream) || !_streams.TryGetValue(stream, out var state))
            return [];

        lock (state.Sync)
            return state.Items.ToList();
    }

    /// <summary>Ищет пропущенные события после lastKnownSeq; null означает требование снимка.</summary>
    public HistoryLookupResult Lookup(string stream, long? lastKnownSeq)
    {
        if (string.IsNullOrWhiteSpace(stream) || !_streams.TryGetValue(stream, out var state))
        {
            if (lastKnownSeq == 0)
                return new HistoryLookupResult(0, false, []);
            return new HistoryLookupResult(0, true, []);
        }

        lock (state.Sync)
        {
            var currentSeq = state.LastSeq;
            if (lastKnownSeq == null || lastKnownSeq < 0 || lastKnownSeq > currentSeq)
                return new HistoryLookupResult(currentSeq, true, []);

            if (state.Items.Count == 0)
                return new HistoryLookupResult(currentSeq, lastKnownSeq != currentSeq, []);

            var oldestSeq = state.Items[0].Seq;
            if (lastKnownSeq < oldestSeq - 1)
                return new HistoryLookupResult(currentSeq, true, []);

            var missed = state.Items
                .Where(envelope => envelope.Seq > lastKnownSeq.Value)
                .OrderBy(envelope => envelope.Seq)
                .ToList();
            return new HistoryLookupResult(currentSeq, false, missed);
        }
    }

    private sealed class StreamState
    {
        public object Sync { get; } = new();
        public List<RealtimeEventEnvelope> Items { get; } = [];
        public long LastSeq { get; set; }
    }
}
