using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Ответ GET /api/world/substances: все 58 веществ + сводка по видам тел и сред.
/// </summary>
public sealed class SubstanceLedgerResponse
{
    [JsonPropertyName("substances")]
    public IReadOnlyList<SubstanceLedgerRowDto> Substances { get; init; } = [];

    [JsonPropertyName("byBodyKind")]
    public IReadOnlyList<SubstanceBodySummaryDto> ByBodyKind { get; init; } = [];
}
