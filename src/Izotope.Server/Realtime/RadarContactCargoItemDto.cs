using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Строка трюма в карточке /api/radar/contact.</summary>
public sealed record RadarContactCargoItemDto
{
    [JsonPropertyName("ledgerId")]
    public required string LedgerId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("tier")]
    public int Tier { get; init; }

    [JsonPropertyName("amount")]
    public required string Amount { get; init; }
}
