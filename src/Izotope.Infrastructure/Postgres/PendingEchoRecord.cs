namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Отражённое от объекта эхо сканера, летящее обратно к отправителю.
/// </summary>
public sealed class PendingEchoRecord
{
    public long Id { get; init; }
    public long SenderPlayerId { get; init; }
    public long SenderShipId { get; init; }
    public long TargetEntityId { get; init; }
    public long TargetX { get; init; }
    public long TargetY { get; init; }
    public string TargetTemplate { get; init; } = string.Empty;
    public long HitTurn { get; init; }
    public long ArrivalTurn { get; init; }
    public long WaveId { get; init; }
    public DateTimeOffset? ArrivalUtc { get; init; }
    public bool CompositionRevealed { get; init; } = true;
}
