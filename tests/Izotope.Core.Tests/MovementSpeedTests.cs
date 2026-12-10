using Izotope.Core.Blueprints;
using Izotope.Server.Features.Turns;
using Izotope.Server.Services;

namespace Izotope.Core.Tests;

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

    private sealed class FakeStats : IShipStatsProvider
    {
        private readonly long _maxSpeed;

        public FakeStats(long maxSpeed)
        {
            _maxSpeed = maxSpeed;
        }

        public Task<EntityComputedStats> GetShipStatsAsync(
            long shipEntityId,
            CancellationToken ct = default) =>
            Task.FromResult(new EntityComputedStats { MaxSpeed = _maxSpeed });
    }
}
