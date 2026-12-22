namespace Izotope.Server.Features.Mechanics.Disintegration;

/// <summary>Заказ расщепления: источник сырья, остаток, прогресс по ходам и причина паузы.</summary>
public sealed class DisintegrationOrder
{
    public long SourceEntityId { get; set; }
    public string Initial { get; set; } = "0";
    public string Remaining { get; set; } = "0";
    public long StartedTurn { get; set; }
    public long LastTickTurn { get; set; } = -1;
    public long RateRemainder { get; set; }
    public string? PauseReason { get; set; }
}
