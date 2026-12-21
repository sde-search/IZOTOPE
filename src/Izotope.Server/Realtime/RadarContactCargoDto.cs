using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Блок трюма своей цели в карточке /api/radar/contact.</summary>
public sealed record RadarContactCargoDto
{
    [JsonPropertyName("used")]
    public required string Used { get; init; }

    [JsonPropertyName("capacity")]
    public required string Capacity { get; init; }

    [JsonPropertyName("overCapacity")]
    public bool OverCapacity { get; init; }

    [JsonPropertyName("items")]
    public IReadOnlyList<RadarContactCargoItemDto> Items { get; init; } = [];
}
