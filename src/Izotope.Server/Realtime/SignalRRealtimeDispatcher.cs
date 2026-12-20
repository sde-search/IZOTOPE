using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;

namespace Izotope.Server.Realtime;

/// <summary>Присваивает Seq на stream, пишет в историю и рассылает через SignalR.</summary>
public sealed class SignalRRealtimeDispatcher : IRealtimeDispatcher
{
    private readonly IHubContext<GameHub> _hub;
    private readonly StreamEventHistory _history;
    private readonly ILogger<SignalRRealtimeDispatcher> _logger;
    private readonly ConcurrentDictionary<string, SequenceBox> _sequences = new();

    public SignalRRealtimeDispatcher(
        IHubContext<GameHub> hub,
        StreamEventHistory history,
        ILogger<SignalRRealtimeDispatcher>? logger = null)
    {
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _logger = logger ?? NullLogger<SignalRRealtimeDispatcher>.Instance;
    }

    public async Task DispatchAsync(
        IReadOnlyList<PendingRealtimeEvent> events,
        CancellationToken ct = default)
    {
        if (events.Count == 0)
            return;

        var envelopes = BuildEnvelopes(events, DateTimeOffset.UtcNow);
        foreach (var envelope in envelopes)
            _history.Append(envelope);

        foreach (var group in envelopes.GroupBy(envelope => envelope.Stream))
        {
            foreach (var envelope in group)
                await _hub.Clients.Group(group.Key).SendAsync("ReceiveEvent", envelope, ct);
        }
    }

    public async Task DispatchTickBundleAsync(
        TickBundleMeta meta,
        IReadOnlyList<PendingRealtimeEvent> events,
        CancellationToken ct = default)
    {
        var envelopes = BuildEnvelopes(events, meta.ServerUtc);
        if (meta.IncludeClock)
        {
            var clockEnvelope = new RealtimeEventEnvelope
            {
                Stream = RealtimeStreams.WorldClock,
                Seq = NextSequence(RealtimeStreams.WorldClock),
                Turn = meta.Turn,
                ServerUtc = meta.ServerUtc,
                Type = RealtimeEventTypes.ClockTick,
                Payload = new ClockTickPayload
                {
                    Turn = meta.Turn,
                    ServerUtc = meta.ServerUtc,
                    NextTickUtc = meta.NextTickUtc,
                    TickDurationMs = meta.TickDurationMs,
                    ConservationBalanced = meta.ConservationBalanced,
                },
            };
            envelopes.Add(clockEnvelope);
        }
        if (envelopes.Count == 0)
            return;
        foreach (var envelope in envelopes)
            _history.Append(envelope);

        foreach (var group in envelopes.GroupBy(envelope => envelope.Stream))
        {
            var bundle = new TickBundleEnvelope
            {
                Turn = meta.Turn,
                ServerUtc = meta.ServerUtc,
                NextTickUtc = meta.NextTickUtc,
                TickDurationMs = meta.TickDurationMs,
                ConservationBalanced = meta.ConservationBalanced,
                Events = group.OrderBy(envelope => envelope.Seq).ToList(),
            };
            await _hub.Clients.Group(group.Key).SendAsync("ReceiveTickBundle", bundle, ct);
        }
    }

    private List<RealtimeEventEnvelope> BuildEnvelopes(
        IReadOnlyList<PendingRealtimeEvent> events,
        DateTimeOffset serverUtc)
    {
        var result = new List<RealtimeEventEnvelope>(events.Count);
        foreach (var pending in events)
        {
            if (string.IsNullOrWhiteSpace(pending.Stream) || string.IsNullOrWhiteSpace(pending.Type))
                continue;
            result.Add(new RealtimeEventEnvelope
            {
                Stream = pending.Stream,
                Seq = NextSequence(pending.Stream),
                Turn = pending.Turn,
                ServerUtc = serverUtc,
                CausationId = pending.CausationId,
                Type = pending.Type,
                Payload = pending.Payload,
            });
        }

        return result;
    }

    private long NextSequence(string stream)
    {
        var box = _sequences.GetOrAdd(stream, _ => new SequenceBox());
        return Interlocked.Increment(ref box.Value);
    }

    private sealed class SequenceBox
    {
        public long Value;
    }
}
