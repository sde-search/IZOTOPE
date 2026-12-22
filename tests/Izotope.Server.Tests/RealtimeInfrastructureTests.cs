using Izotope.Server.Realtime;

namespace Izotope.Server.Tests;

public class RealtimeInfrastructureTests
{
    private static RealtimeEventEnvelope Event(string stream, long seq) => new()
    {
        Stream = stream,
        Seq = seq,
        Turn = 1,
        ServerUtc = DateTimeOffset.UtcNow,
        Type = RealtimeEventTypes.FuelUpdated,
        Payload = new { entityId = "10" },
    };

    [Fact]
    public void History_keeps_ring_of_last_200_and_reports_missed_since_seq()
    {
        var history = new StreamEventHistory();
        for (var seq = 1; seq <= 205; seq++)
            history.Append(Event("entity:10", seq));

        Assert.Equal(205, history.CurrentSeq("entity:10"));
        var snapshot = history.Snapshot("entity:10");
        Assert.Equal(200, snapshot.Count);
        Assert.Equal(6, snapshot[0].Seq);
        Assert.Equal(205, snapshot[^1].Seq);

        var inRange = history.Lookup("entity:10", 202);
        Assert.False(inRange.ResyncRequired);
        Assert.Equal(205, inRange.CurrentSeq);
        Assert.Equal([203, 204, 205], inRange.MissedEvents.Select(e => e.Seq));

        var gap = history.Lookup("entity:10", 4);
        Assert.True(gap.ResyncRequired);
        Assert.Empty(gap.MissedEvents);

        var noSeq = history.Lookup("entity:10", null);
        Assert.True(noSeq.ResyncRequired);
        Assert.Empty(noSeq.MissedEvents);

        var upToDate = history.Lookup("entity:10", 205);
        Assert.False(upToDate.ResyncRequired);
        Assert.Empty(upToDate.MissedEvents);

        var emptyKnown = history.Lookup("entity:999", 0);
        Assert.False(emptyKnown.ResyncRequired);
        Assert.Equal(0, emptyKnown.CurrentSeq);
        Assert.Empty(emptyKnown.MissedEvents);

        var emptyUnknown = history.Lookup("entity:999", null);
        Assert.True(emptyUnknown.ResyncRequired);
    }

    [Fact]
    public void History_assigns_sequences_per_stream_in_current_order()
    {
        var history = new StreamEventHistory();
        history.Append(Event("player:1001", 1));
        history.Append(Event("entity:10", 1));
        history.Append(Event("player:1001", 2));

        var player = history.Lookup("player:1001", 0);
        Assert.False(player.ResyncRequired);
        Assert.Equal(2, player.CurrentSeq);
        Assert.Equal([1, 2], player.MissedEvents.Select(e => e.Seq));

        var entity = history.Lookup("entity:10", 0);
        Assert.Equal(1, entity.CurrentSeq);
        Assert.Single(entity.MissedEvents);
    }

    [Fact]
    public void Buffer_tracks_causation_and_drains_or_clears()
    {
        var buffer = new RealtimeBuffer();
        buffer.SetCausationId(" cmd-1 ");

        buffer.Enqueue("entity:10", 5, RealtimeEventTypes.FuelUpdated, new { fill = "1" });
        buffer.Enqueue("player:1001", 5, RealtimeEventTypes.MechanicUpdated, new { entityId = "10" });

        var drained = buffer.Drain();
        Assert.Equal(2, drained.Count);
        Assert.All(drained, e => Assert.Equal("cmd-1", e.CausationId));
        Assert.Equal("entity:10", drained[0].Stream);
        Assert.Empty(buffer.Drain());

        buffer.Enqueue("entity:10", 6, RealtimeEventTypes.FuelUpdated, new { fill = "2" });
        buffer.Clear();
        Assert.Empty(buffer.Drain());
    }
}
