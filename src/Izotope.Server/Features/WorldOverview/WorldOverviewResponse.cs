using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Ответ эндпоинта GET /api/world/overview.
/// Содержит состояние сгенерированного мира, счётчики сущностей,
/// распределение вещества, координаты корабля игрока и сводку закона сохранения.
/// </summary>
public sealed class WorldOverviewResponse
{
    /// <summary>Признак, что мир был сгенерирован.</summary>
    [JsonPropertyName("isWorldGenerated")]
    public bool IsWorldGenerated { get; init; }

    /// <summary>Сводка закона сохранения материи (null, если мир не сгенерирован).</summary>
    [JsonPropertyName("conservationSummary")]
    public ConservationSummaryDto? ConservationSummary { get; init; }

    /// <summary>Список счётчиков сущностей по шаблонам.</summary>
    [JsonPropertyName("entityTemplateCounts")]
    public IReadOnlyList<EntityTemplateCountDto> EntityTemplateCounts { get; init; }
        = Array.Empty<EntityTemplateCountDto>();

    /// <summary>Распределение вещества по локациям/сущностям.</summary>
    [JsonPropertyName("substanceLocations")]
    public IReadOnlyList<SubstanceLocationDto> SubstanceLocations { get; init; }
        = Array.Empty<SubstanceLocationDto>();

    /// <summary>Координаты корабля игрока (null, если мир не сгенерирован).</summary>
    [JsonPropertyName("playerShip")]
    public PlayerShipCoordinatesDto? PlayerShip { get; init; }
}