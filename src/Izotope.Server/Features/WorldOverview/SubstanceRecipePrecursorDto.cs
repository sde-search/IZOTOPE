using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>Разложение точной партии рецепта на прекурсоры.</summary>
public sealed class SubstanceRecipePrecursorDto
{
    [JsonPropertyName("ledgerId")]
    public required string LedgerId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("amount")]
    public required string Amount { get; init; }
}
