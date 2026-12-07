namespace Izotope.Core.Turns;

/// <summary>
/// Решает, какие фазы часового хода выполнять повторно.
/// Пустой журнал не переигрывает уже открытый ход: доигрывание только если
/// часть фаз этого хода уже записана, а часть ещё нет.
/// </summary>
public static class TurnPhaseGate
{
    public static bool ShouldResumeOpenTurn(IReadOnlySet<int> loggedOrders, IReadOnlyList<int> phaseOrders)
    {
        if (loggedOrders.Count == 0 || phaseOrders.Count == 0)
            return false;

        var known = 0;
        var pending = 0;
        foreach (var order in phaseOrders)
        {
            if (loggedOrders.Contains(order))
                known++;
            else
                pending++;
        }

        return known > 0 && pending > 0;
    }

    public static async Task RunPendingAsync<T>(
        IReadOnlyList<T> phases,
        Func<T, int> orderOf,
        IReadOnlySet<int> alreadyLogged,
        Func<T, CancellationToken, Task> execute,
        Func<int, CancellationToken, Task> markLogged,
        CancellationToken ct = default)
    {
        foreach (var phase in phases)
        {
            ct.ThrowIfCancellationRequested();
            var order = orderOf(phase);
            if (alreadyLogged.Contains(order))
                continue;

            await execute(phase, ct);
            await markLogged(order, ct);
        }
    }
}
