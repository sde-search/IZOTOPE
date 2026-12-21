using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>Рецепт вещества в реестре /api/world/substances (для ярусов 1–3).</summary>
public sealed class SubstanceRecipeDto
{
    [JsonPropertyName("outputAmount")]
    public ulong OutputAmount { get; init; }

    [JsonPropertyName("inputs")]
    public IReadOnlyList<SubstanceRecipeInputDto> Inputs { get; init; } = [];

    [JsonPropertyName("batch")]
    public required string Batch { get; init; }

    [JsonPropertyName("precursors")]
    public IReadOnlyList<SubstanceRecipePrecursorDto> Precursors { get; init; } = [];
}
