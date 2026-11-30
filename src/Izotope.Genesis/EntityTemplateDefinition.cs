namespace Izotope.Genesis;

/// <summary>
/// Определение шаблона сущности: имя, префикс для генерации имени, слоты.
/// </summary>
public sealed class EntityTemplateDefinition
{
    /// <summary>Название шаблона (например, "Star", "RockyPlanet").</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Префикс для генерации буквенно-цифрового имени.</summary>
    public string NamePrefix { get; init; } = string.Empty;

    /// <summary>Список слотов с веществами.</summary>
    public IReadOnlyList<EntityTemplateSlot> Slots { get; init; } = Array.Empty<EntityTemplateSlot>();
}