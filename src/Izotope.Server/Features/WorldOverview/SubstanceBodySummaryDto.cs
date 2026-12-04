using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Строка сводки масс по виду космического тела или среды.
/// </summary>
public sealed class SubstanceBodySummaryDto
{
    [JsonPropertyName("bodyKind")]
    public string BodyKind { get; init; } = string.Empty;

    [JsonPropertyName("ledgerId")]
    public string LedgerId { get; init; } = string.Empty;

    [JsonPropertyName("substanceName")]
    public string SubstanceName { get; init; } = string.Empty;

    [JsonPropertyName("amount")]
    public QuantumMass Amount { get; init; }
}
