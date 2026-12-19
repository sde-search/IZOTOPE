namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Состояние очереди строителя.</summary>
public sealed class ConstructionStatusResponse
{
    public required string EntityId { get; init; }
    public required IReadOnlyList<ConstructionStatusOrder> Orders { get; init; }
    public required ConstructionQueueInfo Queue { get; init; }
    public required string TickUnit { get; init; }
}
