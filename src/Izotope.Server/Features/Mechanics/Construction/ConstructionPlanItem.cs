namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Одно вещество в плане постройки: минимум, наличие и достаточно ли.</summary>
public sealed class ConstructionPlanItem
{
    public required uint LedgerId { get; init; }
    public required string Name { get; init; }
    public required string MinMass { get; init; }
    public required string Available { get; init; }
    public bool Enough { get; init; }
}
