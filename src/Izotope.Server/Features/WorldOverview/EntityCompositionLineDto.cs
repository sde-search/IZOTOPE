using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Одна строка состава сущности: вещество и его количество.
/// <c>ledgerId</c> и <c>amount</c> — строками, чтобы браузер не терял точность.
/// </summary>
public sealed class EntityCompositionLineDto
{
    [JsonPropertyName("ledgerId")]
    public required string LedgerId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("amount")]
    public required QuantumMass Amount { get; init; }
}
