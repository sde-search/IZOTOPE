using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Список всех открытых игроком тел: GET /api/radar/discoveries. Без сырых координат.</summary>
public sealed record RadarDiscoveriesDto
{
    [JsonPropertyName("observerEntityId")]
    public required string ObserverEntityId { get; init; }

    [JsonPropertyName("total")]
    public int Total { get; init; }

    [JsonPropertyName("discoveries")]
    public IReadOnlyList<RadarDiscoveryDto> Discoveries { get; init; } = [];
}

/// <summary>Одно открытое игроком тело с расстоянием, пеленгом и снимком состава.</summary>
public sealed record RadarDiscoveryDto
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }

    [JsonPropertyName("distance")]
    public double Distance { get; init; }

    [JsonPropertyName("bearingDeg")]
    public double BearingDeg { get; init; }

    [JsonPropertyName("primaryColor")]
    public required string PrimaryColor { get; init; }

    [JsonPropertyName("accentColor")]
    public required string AccentColor { get; init; }

    [JsonPropertyName("hasRings")]
    public bool HasRings { get; init; }

    [JsonPropertyName("discoveredAtUtc")]
    public DateTimeOffset DiscoveredAtUtc { get; init; }

    [JsonPropertyName("lastScannedAtUtc")]
    public DateTimeOffset? LastScannedAtUtc { get; init; }

    [JsonPropertyName("totalMass")]
    public string? TotalMass { get; init; }

    [JsonPropertyName("tiers")]
    public IReadOnlyList<int> Tiers { get; init; } = [];

    [JsonPropertyName("composition")]
    public IReadOnlyList<RadarContactSubstanceDto> Composition { get; init; } = [];

    /// <summary>snapshot — сохранённый при сканировании снимок; currentFallback — пересчёт по текущим слотам.</summary>
    [JsonPropertyName("compositionSource")]
    public required string CompositionSource { get; init; }

    [JsonPropertyName("systemEntityId")]
    public string? SystemEntityId { get; init; }

    [JsonPropertyName("systemName")]
    public string? SystemName { get; init; }

    [JsonPropertyName("orbit")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OrbitInfoDto? Orbit { get; init; }
}

/// <summary>Снимок состава, сохраняемый в player_discovered_entities.composition_snapshot_json.</summary>
public sealed record RadarDiscoveryCompositionSnapshotDto
{
    [JsonPropertyName("totalMass")]
    public string TotalMass { get; init; } = "0";

    [JsonPropertyName("tiers")]
    public IReadOnlyList<int> Tiers { get; init; } = [];

    [JsonPropertyName("composition")]
    public IReadOnlyList<RadarContactSubstanceDto> Composition { get; init; } = [];
}
