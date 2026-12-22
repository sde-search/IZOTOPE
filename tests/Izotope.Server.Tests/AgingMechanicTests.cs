using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Aging;

namespace Izotope.Server.Tests;

public class AgingMechanicTests
{
    [Fact]
    public void Initial_state_uses_fixed_lifetime()
    {
        var mechanic = new AgingMechanic();
        var state = mechanic.CreateInitialState(Context("48"));
        using var document = JsonDocument.Parse(state);
        Assert.Equal(48, document.RootElement.GetProperty("lifetime").GetInt64());
        Assert.Equal(0, document.RootElement.GetProperty("progress").GetInt64());
        Assert.False(document.RootElement.GetProperty("expired").GetBoolean());
        Assert.Equal(48, mechanic.Evaluate(Context("48")).Value);
    }

    [Fact]
    public void Random_lifetime_is_stable_for_the_same_seed()
    {
        var mechanic = new AgingMechanic();
        var random = """{"rule":"range","min":"10","max":"20","step":"2"}""";

        var first = mechanic.CreateInitialState(Context(random, seed: 7));
        var second = mechanic.CreateInitialState(Context(random, seed: 7));

        Assert.Equal(first, second);
    }

    [Fact]
    public void Tick_increases_progress_and_emits_once_at_expiry()
    {
        var mechanic = new AgingMechanic();
        var context = Context("2");
        var runtime = Runtime(context, mechanic.CreateInitialState(context));

        var first = mechanic.OnTick(runtime);
        var firstState = Parse(first.OfType<SetStateEffect>().Single().Json);
        Assert.Equal(1, firstState.GetProperty("progress").GetInt64());
        Assert.False(firstState.GetProperty("expired").GetBoolean());
        Assert.Empty(first.OfType<EmitEventEffect>());

        runtime = Runtime(context, first.OfType<SetStateEffect>().Single().Json);
        var second = mechanic.OnTick(runtime);
        var secondState = Parse(second.OfType<SetStateEffect>().Single().Json);
        Assert.True(secondState.GetProperty("expired").GetBoolean());
        Assert.Equal(2, secondState.GetProperty("progress").GetInt64());
        Assert.Single(second.OfType<EmitEventEffect>());

        runtime = Runtime(context, second.OfType<SetStateEffect>().Single().Json);
        var third = mechanic.OnTick(runtime);
        Assert.Empty(third.OfType<EmitEventEffect>());
    }

    [Fact]
    public void Lifetime_one_expires_on_first_tick()
    {
        var mechanic = new AgingMechanic();
        var context = Context("1");
        var runtime = Runtime(context, mechanic.CreateInitialState(context));

        var effects = mechanic.OnTick(runtime);

        var state = Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.True(state.GetProperty("expired").GetBoolean());
        Assert.Equal(1, state.GetProperty("progress").GetInt64());
        Assert.Single(effects.OfType<EmitEventEffect>());
    }

    private static MechanicContext Context(string lifetime, ulong seed = 0) => new()
    {
        Cells = [],
        TotalMass = UInt128.Zero,
        Properties = [],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AgingMechanic.LifetimeParameter] = lifetime,
        },
        Traits = MaterialTraitRegistry.Default,
        Seed = seed,
    };

    private static MechanicRuntimeContext Runtime(MechanicContext context, string state) => new()
    {
        Context = context,
        EntityId = new EntityId(10),
        StateJson = state,
        Turn = 1,
        World = new FakeWorld(),
        Seed = context.Seed,
    };

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private sealed class FakeWorld : IWorldView
    {
        public Task<Izotope.Core.Storage.WorldEntityRecord?> GetEntityAsync(
            long entityId, CancellationToken ct = default) =>
            Task.FromResult<Izotope.Core.Storage.WorldEntityRecord?>(null);

        public Task<IReadOnlyList<Izotope.Core.Storage.WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Izotope.Core.Storage.WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(
                new Dictionary<LedgerId, UInt128>());
    }
}
