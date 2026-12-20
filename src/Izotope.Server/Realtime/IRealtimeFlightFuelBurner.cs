namespace Izotope.Server.Realtime;

/// <summary>Расход топлива в полёте по dtSeconds (реализуется FuelTurnHandler).</summary>
public interface IRealtimeFlightFuelBurner
{
    Task<bool> TryBurnForFlightDtAsync(
        long shipId,
        long currentTurn,
        long dtSeconds,
        DateTimeOffset serverUtc,
        SimulationAccumulatorStore? accumulators,
        CancellationToken ct = default);
}
