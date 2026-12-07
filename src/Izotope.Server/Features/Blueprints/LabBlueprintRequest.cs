using Izotope.Core.Blueprints;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Тело сохранения лабораторного чертежа. Количества веществ в нём нет.
/// </summary>
public sealed class LabBlueprintRequest
{
    public string? BlueprintId { get; init; }
    public string Name { get; init; } = "";
    public string Category { get; init; } = "Custom";
    public List<BlueprintGraphNode> Nodes { get; init; } = [];
    public List<BlueprintGraphLink> Links { get; init; } = [];
    public List<BlueprintPropertyUse> Properties { get; init; } = [];
}
