namespace Izotope.Core.Blueprints;

/// <summary>
/// Рекурсивный узел живого экземпляра чертежа (хранится в world_entities.slots JSONB).
/// Может содержать как листовые материалы (Materials), так и вложенные модули (Children).
/// </summary>
public sealed class SlotNode
{
    public required string BlueprintId { get; init; }

    /// <summary>Заполненные материальные слоты (slotId → вещество и масса).</summary>
    public IReadOnlyDictionary<string, MaterialFill> Materials { get; init; } =
        new Dictionary<string, MaterialFill>(StringComparer.Ordinal);

    /// <summary>Вложенные модульные слоты (slotId → дочерний SlotNode).</summary>
    public IReadOnlyDictionary<string, SlotNode> Children { get; init; } =
        new Dictionary<string, SlotNode>(StringComparer.Ordinal);

    /// <summary>Опциональная ссылка на отдельную дочернюю сущность в world_entities (для съёмных модулей).</summary>
    public long? ChildEntityId { get; init; }
}
