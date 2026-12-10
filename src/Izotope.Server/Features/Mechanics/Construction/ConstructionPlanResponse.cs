namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>План постройки для UI, Unity и CLI.</summary>
public sealed class ConstructionPlanResponse
{
    public required string EntityId { get; init; }
    public required string BlueprintId { get; init; }
    public required string BlueprintName { get; init; }
    public required string Category { get; init; }
    public required string Domain { get; init; }
    public required IReadOnlyList<ConstructionPlanItem> Required { get; init; }
    public required string TotalMinMass { get; init; }
    public required ConstructionQueueInfo Queue { get; init; }
    public long Rate { get; init; }
    public long Radius { get; init; }
    public required string TickUnit { get; init; }
    public long EstimatedTicks { get; init; }
    public bool CanBuild { get; init; }
    public required IReadOnlyList<string> Reasons { get; init; }
}
