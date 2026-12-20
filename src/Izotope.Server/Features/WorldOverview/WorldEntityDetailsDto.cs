using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Карточка одной сущности мира: чертёж, стабильный глиф сектора и состав из <c>world_entities.slots</c>.
/// Публичная, только чтение. Все 128-битные значения — строками.
/// </summary>
public sealed class WorldEntityDetailsDto
{
    [JsonPropertyName("id")]
    public required EntityId Id { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("templateName")]
    public required string TemplateName { get; init; }

    /// <summary>Id чертежа, по которому рождена сущность; null у старых записей.</summary>
    [JsonPropertyName("blueprintId")]
    public string? BlueprintId { get; init; }

    /// <summary>Родительская сущность (например, звезда для планеты).</summary>
    [JsonPropertyName("parentEntityId")]
    public EntityId? ParentEntityId { get; init; }

    /// <summary>Стабильный глиф сектора (координаты скрыты).</summary>
    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }

    /// <summary>Сумма масс всех ячеек состава; при пустых слотах — <c>"0"</c>.</summary>
    [JsonPropertyName("totalMass")]
    public required QuantumMass TotalMass { get; init; }

    /// <summary>Вещества из слотов; пустые слоты дают пустой список.</summary>
    [JsonPropertyName("composition")]
    public required IReadOnlyList<EntityCompositionLineDto> Composition { get; init; }

    /// <summary>Id свойств, подключённых в графе чертежа.</summary>
    [JsonPropertyName("properties")]
    public IReadOnlyList<string> Properties { get; init; } = [];
}
