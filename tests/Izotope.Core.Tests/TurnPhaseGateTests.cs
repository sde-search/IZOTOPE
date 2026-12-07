using Izotope.Core.Turns;

namespace Izotope.Core.Tests;

public class TurnPhaseGateTests
{
    private static readonly int[] Orders = [100, 200, 300];

    [Fact]
    public void Empty_log_does_not_resume_the_open_turn()
    {
        Assert.False(TurnPhaseGate.ShouldResumeOpenTurn(new HashSet<int>(), Orders));
    }

    [Fact]
    public void Partial_log_resumes_only_the_missing_phases()
    {
        Assert.True(TurnPhaseGate.ShouldResumeOpenTurn(new HashSet<int> { 100 }, Orders));
        Assert.False(TurnPhaseGate.ShouldResumeOpenTurn(new HashSet<int> { 100, 200, 300 }, Orders));
    }

    [Fact]
    public async Task Second_pass_of_the_same_turn_does_not_call_a_logged_phase()
    {
        var calls = new Dictionary<int, int> { [100] = 0, [300] = 0 };
        var logged = new HashSet<int>();
        var phases = new[] { 100, 300 };

        await TurnPhaseGate.RunPendingAsync(
            phases,
            order => order,
            logged,
            (order, _) =>
            {
                calls[order]++;
                return Task.CompletedTask;
            },
            (order, _) =>
            {
                logged.Add(order);
                return Task.CompletedTask;
            });

        await TurnPhaseGate.RunPendingAsync(
            phases,
            order => order,
            logged,
            (order, _) =>
            {
                calls[order]++;
                return Task.CompletedTask;
            },
            (order, _) =>
            {
                logged.Add(order);
                return Task.CompletedTask;
            });

        Assert.Equal(1, calls[100]);
        Assert.Equal(1, calls[300]);
    }
}
