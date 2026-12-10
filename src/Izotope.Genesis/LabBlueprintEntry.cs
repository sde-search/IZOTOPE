using Izotope.Core.Blueprints;

namespace Izotope.Genesis;

/// <summary>Лабораторный чертёж, пригодный для рождения тела.</summary>
public sealed class LabBlueprintEntry
{
    public required string BlueprintId { get; init; }
    public required string Category { get; init; }
    public required BlueprintGraph Graph { get; init; }
}
