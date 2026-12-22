using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Общий контекст одного часового тика, передаваемый по конвейеру IServerTurnPhase.
/// </summary>
public sealed class TurnTickContext
{
    public long CurrentTurn { get; }
    public long DtSeconds { get; init; } = 3600;
    /// <summary>Абсолютные секунды симуляции после этого тика (для орбит и dt-независимых законов).</summary>
    public long SimSeconds { get; init; }
    public DateTimeOffset ServerUtc { get; init; } = DateTimeOffset.UtcNow;
    public IRealtimeBuffer? Realtime { get; init; }
    public HashSet<long> MovedShipIds { get; } = [];
    public long ShipsMoved { get; set; }
    public long ShipsArrived { get; set; }

    public TurnTickContext(long currentTurn)
    {
        CurrentTurn = currentTurn;
    }
}
