using Izotope.Server.Features.Turns;

namespace Izotope.Server.Tests;

public class TurnTimerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 20, 35, 0, TimeSpan.Zero);
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    [Fact]
    public void ResolveInitial_without_saved_returns_fresh_interval()
    {
        var resolved = TurnSchedule.ResolveInitial(null, Now, OneSecond);
        Assert.Equal(Now.AddSeconds(1), resolved.NextUtc);
        Assert.False(resolved.ResetStaleFuture);
    }

    [Fact]
    public void ResolveInitial_accepts_saved_schedule_within_next_interval()
    {
        var saved = Now.AddMilliseconds(500);
        var resolved = TurnSchedule.ResolveInitial(saved, Now, OneSecond);
        Assert.Equal(saved, resolved.NextUtc);
        Assert.False(resolved.ResetStaleFuture);
    }

    [Fact]
    public void ResolveInitial_keeps_overdue_saved_schedule_for_immediate_catchup()
    {
        var saved = Now.AddMinutes(-5);
        var resolved = TurnSchedule.ResolveInitial(saved, Now, OneSecond);
        Assert.Equal(saved, resolved.NextUtc);
        Assert.False(resolved.ResetStaleFuture);
    }

    [Fact]
    public void ResolveInitial_resets_stale_future_deadline_from_old_hourly_mode()
    {
        // Ровно баг :7778: сохранённый дедлайн на 16 минут вперёд при интервале 1с.
        var saved = Now.AddMinutes(16);
        var resolved = TurnSchedule.ResolveInitial(saved, Now, OneSecond);
        Assert.Equal(Now.AddSeconds(1), resolved.NextUtc);
        Assert.True(resolved.ResetStaleFuture);
    }
}
