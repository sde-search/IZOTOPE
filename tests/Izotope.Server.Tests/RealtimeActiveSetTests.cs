using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Aging;
using Izotope.Server.Realtime;

namespace Izotope.Server.Tests;

public class RealtimeActiveSetTests
{
    [Fact]
    public void Active_tracker_adds_removes_and_snapshots_flags()
    {
        var tracker = new ActiveEntityTracker();
        tracker.Add(10, ActiveFlags.InTransit);
        tracker.Add(10, ActiveFlags.IdleHarvest);
        tracker.Add(20, ActiveFlags.Ai);
        Assert.Equal(2, tracker.Count);
        Assert.True(tracker.Has(10, ActiveFlags.InTransit | ActiveFlags.IdleHarvest));
        Assert.False(tracker.Has(20, ActiveFlags.Mining));

        tracker.Remove(10, ActiveFlags.InTransit);
        Assert.True(tracker.Has(10, ActiveFlags.IdleHarvest));
        tracker.Remove(10, ActiveFlags.IdleHarvest);
        Assert.False(tracker.IsActive(10));
        tracker.Set(20, ActiveFlags.None);
        Assert.Equal(0, tracker.Count);
    }

    [Fact]
    public async Task Accumulator_store_flushes_dirty_batch_and_clears_dirty()
    {
        var saved = new List<IReadOnlyList<Izotope.Infrastructure.Postgres.SimulationAccumulatorRecord>>();
        var store = new SimulationAccumulatorStore(saveBatch: (batch, _) =>
        {
            saved.Add(batch.ToList());
            return Task.CompletedTask;
        });

        store.Update(10, state => state.DistRemainder = 123);
        Assert.True(store.Get(10).IsDirty);
        await store.FlushAsync();
        var batch = Assert.Single(saved);
        var record = Assert.Single(batch);
        Assert.Equal(10, record.EntityId);
        Assert.Contains("\"distRem\":123", record.StateJson);
        Assert.False(store.Get(10).IsDirty);

        await store.FlushAsync();
        Assert.Single(saved);

        store.Update(10, state => state.BurnRemainder = 5);
        await store.CheckpointEntityAsync(10);
        Assert.Equal(2, saved.Count);
        Assert.False(store.Get(10).IsDirty);
    }

    [Fact]
    public void AgingMechanic_is_lazy_under_realtime_interval()
    {
        var mechanic = new AgingMechanic(new SimulationOptions { AgingIntervalSeconds = 60 });
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Parameters = new Dictionary<string, string>
            {
                [AgingMechanic.LifetimeParameter] = "48",
            },
            Traits = MaterialTraitRegistry.Default,
        };
        var state = mechanic.CreateInitialState(context);

        var early = mechanic.OnTick(Runtime(context, state, turn: 1));
        Assert.Empty(early);

        var due = mechanic.OnTick(Runtime(context, state, turn: 60));
        var effect = Assert.Single(due.OfType<SetStateEffect>());
        Assert.Contains("\"progress\":1", effect.Json);
        Assert.Contains("\"lastAgingTurn\":60", effect.Json);

        var next = mechanic.OnTick(Runtime(context, effect.Json, turn: 61));
        Assert.Empty(next);
        var later = mechanic.OnTick(Runtime(context, effect.Json, turn: 120));
        Assert.Contains("\"progress\":2", later.OfType<SetStateEffect>().Single().Json);
    }

    private static MechanicRuntimeContext Runtime(
        MechanicContext context,
        string state,
        long turn) => new()
    {
        Context = context,
        EntityId = new EntityId(10),
        StateJson = state,
        Turn = turn,
        DtSeconds = 1,
        AgingIntervalSeconds = 60,
        World = new FakeWorld(),
    };

    private sealed class FakeWorld : Izotope.Core.Mechanics.IWorldView
    {
        public Task<Izotope.Core.Storage.WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult<Izotope.Core.Storage.WorldEntityRecord?>(null);

        public Task<IReadOnlyList<Izotope.Core.Storage.WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Izotope.Core.Storage.WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(new Dictionary<LedgerId, UInt128>());
    }
}
