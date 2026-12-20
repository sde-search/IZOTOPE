namespace Izotope.Core.Mechanics;

/// <summary>
/// Списание топлива за час полёта. Фаза 100 вызывает все реализации;
/// новый контур расхода регистрируется в DI, Features/Turns не правится.
/// </summary>
public interface IFlightFuelBurner
{
    Task<bool> TryBurnForFlightAsync(long shipId, long currentTurn, CancellationToken ct = default);
}
