namespace Izotope.Core.Blueprints;

/// <summary>
/// Чертёж лаборатории: имя, категория и плоский список ячеек с массой.
/// Связи и координаты холста убраны; поле Links осталось только для чтения старых файлов и игнорируется.
/// </summary>
public sealed class BlueprintGraph
{
    public required string Name { get; init; }
    public required IReadOnlyList<BlueprintGraphNode> Nodes { get; init; }
    public IReadOnlyList<BlueprintGraphLink> Links { get; init; } = [];
    public IReadOnlyList<BlueprintPropertyUse> Properties { get; init; } = [];

    /// <summary>Необязательные роли чертежа (`player_start`, `builder`, `base`, ...).</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];
}
