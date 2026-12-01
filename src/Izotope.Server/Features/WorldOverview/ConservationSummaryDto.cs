using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Сводка закона сохранения материи: сколько создано,
/// куда распределено, сколько осталось, сходится ли баланс.
/// </summary>
public sealed class ConservationSummaryDto
{
    /// <summary>Сколько всего материи эмитировано при BIG_BANG.</summary>
    [JsonPropertyName("totalEmitted")]
    public required QuantumMass TotalEmitted { get; init; }

    /// <summary>Сколько материи выделено на все сущности.</summary>
    [JsonPropertyName("allocatedToEntities")]
    public required QuantumMass AllocatedToEntities { get; init; }

    /// <summary>Сколько материи осталось на FREE_SPACE (нераспределённый фон).</summary>
    [JsonPropertyName("remainingFreeSpace")]
    public required QuantumMass RemainingFreeSpace { get; init; }

    /// <summary>Распределение по шаблонам.</summary>
    [JsonPropertyName("allocatedByTemplate")]
    public IReadOnlyList<AccountAllocationDto> AllocatedByTemplate { get; init; }
        = Array.Empty<AccountAllocationDto>();

    /// <summary>
    /// Сходится ли баланс леджера: FREE_SPACE + VAULT + ENTROPY = дебет BIG_BANG.
    /// Перерасход (дебет больше кредита) — это дисбаланс, а не огромный остаток.
    /// </summary>
    [JsonPropertyName("isBalanced")]
    public bool IsBalanced { get; init; }
}