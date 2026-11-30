using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Количество созданных сущностей одного шаблона.
/// </summary>
public sealed class EntityTemplateCountDto
{
    /// <summary>Название шаблона сущности (например, "Звезда", "Плотная планета").</summary>
    [JsonPropertyName("templateName")]
    public required string TemplateName { get; init; }

    /// <summary>Количество экземпляров данного шаблона в мире.</summary>
    [JsonPropertyName("count")]
    public long Count { get; init; }
}