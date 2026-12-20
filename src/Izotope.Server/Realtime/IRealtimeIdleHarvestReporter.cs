namespace Izotope.Server.Realtime;

/// <summary>
/// Необязательный контракт сборщика топлива: позволяет фазе 200 получить события
/// entity.fuel.updated без изменения интерфейса IIdleFuelHarvester в Izotope.Core.
/// </summary>
public interface IRealtimeIdleHarvestReporter
{
    Task ProcessIdleHarvestRealtimeAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        IRealtimeBuffer buffer,
        CancellationToken ct = default);
}
