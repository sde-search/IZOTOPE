using Izotope.Core.Blueprints;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Тело сохранения лабораторного чертежа: плоский список ячеек с массой.
/// </summary>
public sealed class LabBlueprintRequest
{
    public string? BlueprintId { get; init; }
    public string Name { get; init; } = "";
    public string Category { get; init; } = "Custom";
    public List<BlueprintGraphNode> Nodes { get; init; } = [];
    public List<BlueprintPropertyUse> Properties { get; init; } = [];
    public List<string>? Roles { get; init; }
}
