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

    [JsonPropertyName("totalMass")]
    public string? TotalMass { get; init; }

    [JsonPropertyName("compositionSource")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompositionSource { get; init; }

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

    /// <summary>Корабль-носитель, если цель — смонтированный ShipModule.</summary>
    [JsonPropertyName("mountedOnEntityId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MountedOnEntityId { get; init; }

    [JsonPropertyName("mountedOnName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MountedOnName { get; init; }

    /// <summary>Модули, смонтированные на корабле-цели.</summary>
    [JsonPropertyName("mountedModules")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<RadarContactMountedModuleDto>? MountedModules { get; init; }

    /// <summary>Публичный сброшенный контейнер: доступность и радиус взаимодействия.</summary>
    [JsonPropertyName("container")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RadarContactContainerDto? Container { get; init; }

    /// <summary>Орбита открытой charted-планеты; иначе null/не сериализуется.</summary>
    [JsonPropertyName("orbit")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OrbitInfoDto? Orbit { get; init; }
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
