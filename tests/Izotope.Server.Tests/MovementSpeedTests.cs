using Izotope.Core.Blueprints;
using Izotope.Server.Features.Turns;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class MovementSpeedTests
{
    [Fact]
    public async Task Saved_course_speed_is_replaced_by_actual_stats()
    {
        var speed = await MovementAndFuelPhase.ResolveSpeedAsync(
            33720, savedSpeed: 1, new FakeStats(5));

        Assert.Equal(5, speed);
        Assert.True(MovementAndFuelPhase.CanMove(speed));
    }

    [Fact]
    public async Task Zero_actual_speed_does_not_move()
    {
        var speed = await MovementAndFuelPhase.ResolveSpeedAsync(
            33720, savedSpeed: 42, new FakeStats(0));

        Assert.Equal(0, speed);
        Assert.False(MovementAndFuelPhase.CanMove(speed));
    }

    [Fact]
    public async Task Without_provider_keeps_saved_speed()
    {
        var speed = await MovementAndFuelPhase.ResolveSpeedAsync(33720, 42, null);
        Assert.Equal(42, speed);
    }

    [Fact]
    public async Task Arbitrary_built_ship_id_gets_its_own_speed()
    {
        var stats = new FakeStats(21);
        var speed = await MovementAndFuelPhase.ResolveSpeedAsync(34062, savedSpeed: 42, stats);

        Assert.Equal(21, speed);
        Assert.Equal(34062, stats.LastEntityId);
    }

    private sealed class FakeStats : IShipStatsProvider
    {
        private readonly long _maxSpeed;

        public FakeStats(long maxSpeed)
        {
            _maxSpeed = maxSpeed;
        }

        public long LastEntityId { get; private set; }

        public Task<EntityComputedStats> GetShipStatsAsync(
            long shipEntityId,
            CancellationToken ct = default)
        {
            LastEntityId = shipEntityId;
            return Task.FromResult(new EntityComputedStats { MaxSpeed = _maxSpeed });
        }
    }
}
