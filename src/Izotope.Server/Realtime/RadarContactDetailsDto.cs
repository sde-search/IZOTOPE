using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Полная карточка открытой цели: GET /api/radar/contact/{targetEntityId}. Без сырых x/y.</summary>
public sealed record RadarContactDetailsDto
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }

    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>charted | own | passive</summary>
    [JsonPropertyName("source")]
    public required string Source { get; init; }

    [JsonPropertyName("discoveredAtUtc")]
    public DateTimeOffset? DiscoveredAtUtc { get; init; }

    [JsonPropertyName("bearingDeg")]
    public double BearingDeg { get; init; }

    [JsonPropertyName("distance")]
    public double Distance { get; init; }

    /// <summary>Время, на которое рассчитаны bearingDeg/distance и скорости движения.</summary>
    [JsonPropertyName("observedAtUtc")]
    public DateTimeOffset? ObservedAtUtc { get; init; }

    [JsonPropertyName("bearingRateMicroDegPerSec")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? BearingRateMicroDegPerSec { get; init; }

    [JsonPropertyName("distanceRateMicroUnitsPerSec")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DistanceRateMicroUnitsPerSec { get; init; }

    [JsonPropertyName("motionValidUntilUtc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? MotionValidUntilUtc { get; init; }

    [JsonPropertyName("orbitRadius")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OrbitRadius { get; init; }

    [JsonPropertyName("orbitPeriodSeconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OrbitPeriodSeconds { get; init; }

    [JsonPropertyName("totalMass")]
    public required string TotalMass { get; init; }

    [JsonPropertyName("blueprintCode")]
    public string? BlueprintCode { get; init; }

    [JsonPropertyName("extractable")]
    public bool Extractable { get; init; }

    /// <summary>Ярусы веществ, найденных в составе (доступные тиры для добычи).</summary>
    [JsonPropertyName("tiers")]
    public IReadOnlyList<int> Tiers { get; init; } = [];

    [JsonPropertyName("composition")]
    public IReadOnlyList<RadarContactSubstanceDto> Composition { get; init; } = [];

    /// <summary>Id свойств, подключённых к чертежу сущности.</summary>
    [JsonPropertyName("properties")]
    public IReadOnlyList<string> Properties { get; init; } = [];

    /// <summary>Навигация своей цели; null для charted/passive/чужих.</summary>
    [JsonPropertyName("navigation")]
    public RadarContactNavigationDto? Navigation { get; init; }

    /// <summary>Топливо своей цели; null для charted/passive/чужих или без сервисов.</summary>
    [JsonPropertyName("fuel")]
    public RadarContactFuelDto? Fuel { get; init; }

    /// <summary>Трюм своей цели; null для charted/passive/чужих или без сервисов.</summary>
    [JsonPropertyName("cargo")]
    public RadarContactCargoDto? Cargo { get; init; }
}

/// <summary>Строка состава в карточке открытой цели.</summary>
public sealed record RadarContactSubstanceDto
{
    [JsonPropertyName("substanceId")]
    public required string SubstanceId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("tier")]
    public int Tier { get; init; }

    [JsonPropertyName("amount")]
    public required string Amount { get; init; }

    [JsonPropertyName("sharePermille")]
    public int SharePermille { get; init; }
}
