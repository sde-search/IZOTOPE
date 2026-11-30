namespace Izotope.Genesis;

/// <summary>
/// Описание одного слота в шаблоне сущности.
/// </summary>
public sealed class EntityTemplateSlot
{
    /// <summary>Имя слота (например, "engine", "core", "crust").</summary>
    public string SlotName { get; init; } = string.Empty;

    /// <summary>Название вещества-заполнителя.</summary>
    public string SubstanceName { get; init; } = string.Empty;

    /// <summary>Количество вещества в слоте (строка для UInt128).</summary>
    public string Amount { get; init; } = "0";
}