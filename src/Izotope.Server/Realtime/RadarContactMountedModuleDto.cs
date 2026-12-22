using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Модуль, смонтированный на корабле-носителе (в карточке /api/radar/contact).</summary>
public sealed record RadarContactMountedModuleDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("blueprintId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BlueprintId { get; init; }

    [JsonPropertyName("mass")]
    public string Mass { get; init; } = "0";

    [JsonPropertyName("mechanics")]
    public IReadOnlyList<string> Mechanics { get; init; } = [];
}
