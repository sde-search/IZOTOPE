namespace Izotope.Core.Blueprints;

/// <summary>
/// Чертёж лаборатории: имя и связанные слоты. Массы в описании нет.
/// </summary>
public sealed class BlueprintGraph
{
    public required string Name { get; init; }
    public required IReadOnlyList<BlueprintGraphNode> Nodes { get; init; }
    public required IReadOnlyList<BlueprintGraphLink> Links { get; init; }
    public IReadOnlyList<BlueprintPropertyUse> Properties { get; init; } = [];
}
