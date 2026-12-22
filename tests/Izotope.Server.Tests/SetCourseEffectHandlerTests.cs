using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public class SetCourseEffectHandlerTests
{
    private const long ShipId = 10;

    [Fact]
    public async Task Active_course_is_noop()
    {
        var nav = new FakeNavigation { Status = (10, 20, 100L, 200L, 42L) };
        var context = Context(nav);
        var effect = new SetCourseEffect(new EntityId(ShipId), 300, 400);

        await new SetCourseEffectHandler().ApplyAsync(effect, context, default);

        Assert.Equal(0, nav.SetCalls);
        Assert.Empty(context.AppliedCourses);
    }

    [Fact]
    public async Task Target_equal_to_position_is_noop()
    {
        var nav = new FakeNavigation { Status = (100, 200, null, null, null) };
        var context = Context(nav);
        var effect = new SetCourseEffect(new EntityId(ShipId), 100, 200);

        await new SetCourseEffectHandler().ApplyAsync(effect, context, default);

        Assert.Equal(0, nav.SetCalls);
        Assert.Empty(context.AppliedCourses);
    }

    [Fact]
    public async Task Apply_sets_course_and_rollback_removes_it()
    {
        var nav = new FakeNavigation { Status = (10, 20, null, null, null) };
        var context = Context(nav);
        var effect = new SetCourseEffect(new EntityId(ShipId), 300, 400);
        var handler = new SetCourseEffectHandler();

        await handler.ApplyAsync(effect, context, default);

        Assert.Equal(1, nav.SetCalls);
        Assert.Contains(ShipId, context.AppliedCourses);
        Assert.Equal(300, nav.Status!.Value.TargetX);
        Assert.Equal(400, nav.Status!.Value.TargetY);

        await handler.RollbackAsync(effect, context, default);

        Assert.Equal(1, nav.UpdateCalls);
        Assert.Null(nav.Status!.Value.TargetX);
        Assert.Empty(context.AppliedCourses);
    }

    [Fact]
    public async Task Rollback_does_not_touch_preexisting_course()
    {
        var nav = new FakeNavigation { Status = (10, 20, 50L, 60L, 42L) };
        var context = Context(nav);
        var effect = new SetCourseEffect(new EntityId(ShipId), 300, 400);
        var handler = new SetCourseEffectHandler();

        await handler.ApplyAsync(effect, context, default);
        await handler.RollbackAsync(effect, context, default);

        Assert.Equal(0, nav.SetCalls);
        Assert.Equal(0, nav.UpdateCalls);
        Assert.Equal(50, nav.Status!.Value.TargetX);
        Assert.Equal(60, nav.Status!.Value.TargetY);
    }

    [Fact]
    public async Task Race_when_course_appears_during_set_is_noop()
    {
        var nav = new FakeNavigation { Status = (10, 20, null, null, null), ThrowOnSet = true };
        var context = Context(nav);
        var effect = new SetCourseEffect(new EntityId(ShipId), 300, 400);

        await new SetCourseEffectHandler().ApplyAsync(effect, context, default);

        Assert.Equal(1, nav.SetCalls);
        Assert.Empty(context.AppliedCourses);

        await new SetCourseEffectHandler().RollbackAsync(effect, context, default);
        Assert.Equal(0, nav.UpdateCalls);
    }

    private static EffectContext Context(FakeNavigation navigation) => new()
    {
        Turn = 1,
        Navigation = navigation,
    };

    private sealed class FakeNavigation : INavigationRepository
    {
        public (long X, long Y, long? TargetX, long? TargetY, long? Speed)? Status { get; set; }
        public bool ThrowOnSet { get; init; }
        public int SetCalls { get; private set; }
        public int UpdateCalls { get; private set; }

        public Task<(long X, long Y, long? TargetX, long? TargetY, long? Speed)?> GetStatusAsync(
            long shipEntityId, CancellationToken ct = default) =>
            Task.FromResult(Status);

        public Task SetCourseAsync(
            long shipEntityId, long targetX, long targetY, long speed, CancellationToken ct = default)
        {
            SetCalls++;
            if (ThrowOnSet)
                throw new InvalidOperationException("Ship already has an active course");
            var current = Status ?? (0, 0, null, null, null);
            Status = (current.X, current.Y, targetX, targetY, speed);
            return Task.CompletedTask;
        }

        public Task UpdateShipStepAsync(
            long shipEntityId, long newX, long newY, bool arrived, long? nextRemainingHours,
            CancellationToken ct = default)
        {
            UpdateCalls++;
            var current = Status ?? (0, 0, null, null, null);
            Status = arrived
                ? (newX, newY, null, null, null)
                : (newX, newY, current.TargetX, current.TargetY, current.Speed);
            return Task.CompletedTask;
        }
    }
}
