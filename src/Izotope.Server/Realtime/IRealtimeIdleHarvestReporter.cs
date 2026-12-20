namespace Izotope.Server.Realtime;

/// <summary>
/// Необязательный контракт сборщика топлива: позволяет фазе 200 получить события
/// entity.fuel.updated и считать сбор по dtSeconds без изменения IIdleFuelHarvester в Core.
/// </summary>
public interface IRealtimeIdleHarvestReporter
{
    Task ProcessIdleHarvestRealtimeAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        IRealtimeBuffer buffer,
        long dtSeconds,
        SimulationAccumulatorStore? accumulators,
        DateTimeOffset serverUtc,
        CancellationToken ct = default);
}
