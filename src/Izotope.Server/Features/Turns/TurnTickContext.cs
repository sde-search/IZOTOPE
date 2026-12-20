using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Общий контекст одного часового тика, передаваемый по конвейеру IServerTurnPhase.
/// </summary>
public sealed class TurnTickContext
{
    public long CurrentTurn { get; }
    public IRealtimeBuffer? Realtime { get; init; }
    public HashSet<long> MovedShipIds { get; } = [];
    public long ShipsMoved { get; set; }
    public long ShipsArrived { get; set; }

    public TurnTickContext(long currentTurn)
    {
        CurrentTurn = currentTurn;
    }
}
