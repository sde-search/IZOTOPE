using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics;

/// <summary>Снимок чертежа для механики: что строим, из чего и какие свойства переносим.</summary>
public sealed class BlueprintInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public IReadOnlyList<BlueprintCellRef> Cells { get; init; } = [];
    public IReadOnlyList<string> Properties { get; init; } = [];
    public IReadOnlyList<BlueprintGraphNode> Nodes { get; init; } = [];

    public UInt128 TotalMass
    {
        get
        {
            var sum = UInt128.Zero;
            foreach (var cell in Cells)
                sum += cell.Mass;
            return sum;
        }
    }
}
