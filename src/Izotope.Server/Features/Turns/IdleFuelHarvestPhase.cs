using Izotope.Core.Mechanics;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 200: пассивный сбор звёздного ветра для кораблей на стоянке.
/// Контур сбора — IIdleFuelHarvester (Features/Fuel), не этот файл.
/// </summary>
public sealed class IdleFuelHarvestPhase : IServerTurnPhase
{
    public int Order => 200;

    private readonly IReadOnlyList<IIdleFuelHarvester> _harvesters;
    private readonly SimulationAccumulatorStore? _accumulators;

    public IdleFuelHarvestPhase(
        IEnumerable<IIdleFuelHarvester>? harvesters = null,
        SimulationAccumulatorStore? accumulators = null)
    {
        _harvesters = harvesters?.ToList() ?? [];
        _accumulators = accumulators;
    }

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        // Issue #9: сбор через IIdleFuelHarvester
        foreach (var harvester in _harvesters)
        {
            // Issue #19: сбор короны идёт в fill; при 0 fill и отсутствии 302 у звезды корабль остаётся в дрейфе.
            if (context.Realtime != null && harvester is IRealtimeIdleHarvestReporter reporter)
            {
                await reporter.ProcessIdleHarvestRealtimeAsync(
                    context.MovedShipIds, context.CurrentTurn, context.Realtime,
                    context.DtSeconds, _accumulators, context.ServerUtc, ct);
                continue;
            }

            await harvester.ProcessIdleHarvestAsync(context.MovedShipIds, context.CurrentTurn, ct);
        }
    }
}
