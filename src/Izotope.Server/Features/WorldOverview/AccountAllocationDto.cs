using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Распределение материи на один шаблон сущности.
/// </summary>
public sealed class AccountAllocationDto
{
    /// <summary>Название шаблона (Star, RockyPlanet, GasPlanet, PlayerShip).</summary>
    [JsonPropertyName("templateName")]
    public required string TemplateName { get; init; }

    /// <summary>Количество сущностей этого шаблона.</summary>
    [JsonPropertyName("entityCount")]
    public long EntityCount { get; init; }

    /// <summary>Сколько материи выделено на все сущности этого шаблона.</summary>
    [JsonPropertyName("allocatedMass")]
    public required QuantumMass AllocatedMass { get; init; }
}