using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>Вход рецепта: вещество и количество за одну партию.</summary>
public sealed class SubstanceRecipeInputDto
{
    [JsonPropertyName("ledgerId")]
    public required string LedgerId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("amount")]
    public ulong Amount { get; init; }
}
