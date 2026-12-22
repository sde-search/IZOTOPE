namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Заказ в очереди строителя.</summary>
public sealed class ConstructionStatusOrder
{
    public required string Id { get; init; }
    public required string BlueprintId { get; init; }
    public required string Name { get; init; }
    public required string Progress { get; init; }
    public required string TotalMass { get; init; }
    public required string RemainingMass { get; init; }
    public required string RemainingTicks { get; init; }
    public required string RemainingSeconds { get; init; }
    public string? TargetEntityId { get; init; }
}
