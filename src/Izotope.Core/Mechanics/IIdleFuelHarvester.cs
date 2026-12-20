namespace Izotope.Core.Mechanics;

/// <summary>
/// Сбор топлива на стоянке. Фаза 200 вызывает все реализации;
/// новый контур не требует правки Features/Turns.
/// </summary>
public interface IIdleFuelHarvester
{
    Task ProcessIdleHarvestAsync(
        IReadOnlySet<long> movingShipIds,
        long currentTurn,
        CancellationToken ct = default);
}
