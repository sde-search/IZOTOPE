using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Описывает, где и сколько вещества находится.
/// </summary>
public sealed class SubstanceLocationDto
{
    /// <summary>Название или ID сущности-владельца вещества.</summary>
    [JsonPropertyName("entityName")]
    public required string EntityName { get; init; }

    /// <summary>Координата X (долгота).</summary>
    [JsonPropertyName("x")]
    public long X { get; init; }

    /// <summary>Координата Y (широта).</summary>
    [JsonPropertyName("y")]
    public long Y { get; init; }

    /// <summary>Название вещества.</summary>
    [JsonPropertyName("substanceName")]
    public required string SubstanceName { get; init; }

    /// <summary>Количество вещества.</summary>
    [JsonPropertyName("amount")]
    public required QuantumMass Amount { get; init; }

    [JsonPropertyName("blueprintId")]
    public string? BlueprintId { get; init; }
}