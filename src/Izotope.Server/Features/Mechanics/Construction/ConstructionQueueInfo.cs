namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Занятость очереди строителя.</summary>
public sealed class ConstructionQueueInfo
{
    public int Used { get; init; }
    public int Max { get; init; }
}
