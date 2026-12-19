namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Ближайшая разрешённая цель добычи в статусе.</summary>
public sealed class MiningTargetStatus
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string TemplateName { get; init; } = "";
    public long X { get; init; }
    public long Y { get; init; }
    public long DistanceUnits { get; init; }
    public bool InRange { get; init; }
    public int DistanceFactorPermille { get; init; }
}
