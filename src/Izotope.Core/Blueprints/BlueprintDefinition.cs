namespace Izotope.Core.Blueprints;

/// <summary>
/// Неизменяемое описание чертежа сущности или модуля (набор типизированных слотов).
/// </summary>
public sealed class BlueprintDefinition
{
    public required string BlueprintId { get; init; }
    public required string Category { get; init; }
    public required string ResultTemplate { get; init; }
    public required IReadOnlyList<BlueprintSlotDef> Slots { get; init; }
}
