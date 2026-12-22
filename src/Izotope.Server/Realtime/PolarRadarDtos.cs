using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Полярный снапшот радара (без сырых координат x/y).</summary>
public sealed record PolarRadarSnapshotDto
{
    [JsonPropertyName("serverUtc")]
    public DateTimeOffset ServerUtc { get; init; }

    [JsonPropertyName("currentTurn")]
    public long CurrentTurn { get; init; }

    [JsonPropertyName("nextTickUtc")]
    public DateTimeOffset? NextTickUtc { get; init; }

    [JsonPropertyName("tickIntervalSeconds")]
    public int TickIntervalSeconds { get; init; }

    [JsonPropertyName("observer")]
    public required PolarObserverDto Observer { get; init; }

    [JsonPropertyName("passiveRadius")]
    public long PassiveRadius { get; init; }

    [JsonPropertyName("scanner")]
    public PolarScannerDto Scanner { get; init; } = new();

    [JsonPropertyName("contacts")]
    public IReadOnlyList<PolarContactDto> Contacts { get; init; } = [];

    [JsonPropertyName("waves")]
    public IReadOnlyList<PolarWaveDto> Waves { get; init; } = [];

    [JsonPropertyName("echoes")]
    public IReadOnlyList<PolarEchoDto> Echoes { get; init; } = [];

    [JsonPropertyName("activeScan")]
    public PolarActiveScanDto ActiveScan { get; init; } = new();
}

public sealed record PolarObserverDto
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("displayName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DisplayName { get; init; }

    [JsonPropertyName("templateName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TemplateName { get; init; }

    [JsonPropertyName("currentGlyph")]
    public required string CurrentGlyph { get; init; }

    [JsonPropertyName("inTransit")]
    public bool InTransit { get; init; }

    [JsonPropertyName("courseMode")]
    public required string CourseMode { get; init; }

    [JsonPropertyName("targetGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetGlyph { get; init; }

    [JsonPropertyName("headingDeg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HeadingDeg { get; init; }

    [JsonPropertyName("isDrifting")]
    public bool IsDrifting { get; init; }

    [JsonPropertyName("speed")]
    public long Speed { get; init; }

    [JsonPropertyName("maxSpeed")]
    public long MaxSpeed { get; init; }

    [JsonPropertyName("speedUnit")]
    public string SpeedUnit { get; init; } = "ед./ч";

    [JsonPropertyName("remainingDistance")]
    public required string RemainingDistance { get; init; }

    [JsonPropertyName("estimatedArrivalUtc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? EstimatedArrivalUtc { get; init; }

    [JsonPropertyName("antenna")]
    public required PolarAntennaDto Antenna { get; init; }
}

public sealed record PolarAntennaDto
{
    [JsonPropertyName("mode")]
    public required string Mode { get; init; }

    [JsonPropertyName("online")]
    public bool Online { get; init; }

    [JsonPropertyName("offlineUntilTurn")]
    public long OfflineUntilTurn { get; init; }

    [JsonPropertyName("listening")]
    public bool Listening { get; init; }

    [JsonPropertyName("exposed")]
    public bool Exposed { get; init; }
}

public sealed record PolarContactDto
{
    [JsonPropertyName("entityId")]
    public string EntityId { get; init; } = string.Empty;

    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }

    [JsonPropertyName("bearingDeg")]
    public double BearingDeg { get; init; }

    [JsonPropertyName("distance")]
    public double Distance { get; init; }

    [JsonPropertyName("explored")]
    public bool Explored { get; init; }

    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    /// <summary>charted — постоянно открыт; own — свой объект; passive — вплотную.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = "passive";

    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonPropertyName("primaryColor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PrimaryColor { get; init; }

    [JsonPropertyName("accentColor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AccentColor { get; init; }

    [JsonPropertyName("hasRings")]
    public bool HasRings { get; init; }

    [JsonPropertyName("inTransit")]
    public bool InTransit { get; init; }

    [JsonPropertyName("courseMode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CourseMode { get; init; }

    [JsonPropertyName("headingDeg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HeadingDeg { get; init; }

    [JsonPropertyName("targetGlyph")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetGlyph { get; init; }

    [JsonPropertyName("speed")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Speed { get; init; }

    /// <summary>Скорость изменения пеленга цели относительно наблюдателя (микро-градусы/с).</summary>
    [JsonPropertyName("bearingRateMicroDegPerSec")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? BearingRateMicroDegPerSec { get; init; }

    /// <summary>Скорость изменения дистанции цели относительно наблюдателя (микро-единицы/с).</summary>
    [JsonPropertyName("distanceRateMicroUnitsPerSec")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DistanceRateMicroUnitsPerSec { get; init; }

    /// <summary>До какого момента действителен линейный прогноз (граница игрового часа).</summary>
    [JsonPropertyName("motionValidUntilUtc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? MotionValidUntilUtc { get; init; }

    /// <summary>Радиус орбиты цели (справочно для ручного расчёта перехвата).</summary>
    [JsonPropertyName("orbitRadius")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OrbitRadius { get; init; }

    /// <summary>Период орбиты цели в секундах симуляции (справочно).</summary>
    [JsonPropertyName("orbitPeriodSeconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OrbitPeriodSeconds { get; init; }
}

public sealed record PolarWaveDto
{
    [JsonPropertyName("waveId")]
    public long WaveId { get; init; }

    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("isOwn")]
    public bool IsOwn { get; init; }

    [JsonPropertyName("originGlyph")]
    public required string OriginGlyph { get; init; }

    [JsonPropertyName("originBearingDeg")]
    public double OriginBearingDeg { get; init; }

    [JsonPropertyName("originDistance")]
    public double OriginDistance { get; init; }

    [JsonPropertyName("angleStart")]
    public int AngleStart { get; init; }

    [JsonPropertyName("angleEnd")]
    public int AngleEnd { get; init; }

    [JsonPropertyName("currentRadius")]
    public long CurrentRadius { get; init; }

    [JsonPropertyName("maxRadius")]
    public long MaxRadius { get; init; }

    [JsonPropertyName("speedPerTick")]
    public long SpeedPerTick { get; init; }

    [JsonPropertyName("waveSpeedUnitsPerSec")]
    public double WaveSpeedUnitsPerSec { get; init; }

    [JsonPropertyName("emittedAtUtc")]
    public DateTimeOffset EmittedAtUtc { get; init; }

    [JsonPropertyName("anchorUtc")]
    public DateTimeOffset AnchorUtc { get; init; }

    [JsonPropertyName("expiresAtUtc")]
    public DateTimeOffset ExpiresAtUtc { get; init; }
}

public sealed record PolarEchoDto
{
    [JsonPropertyName("echoId")]
    public long EchoId { get; init; }

    [JsonPropertyName("waveId")]
    public long WaveId { get; init; }

    /// <summary>Id цели эха строкой (для безопасной загрузки карточки).</summary>
    [JsonPropertyName("entityId")]
    public string EntityId { get; init; } = string.Empty;

    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }

    /// <summary>Цель закреплена в player_discovered_entities как постоянная.</summary>
    [JsonPropertyName("charted")]
    public bool Charted { get; init; }

    [JsonPropertyName("bearingDeg")]
    public double BearingDeg { get; init; }

    [JsonPropertyName("distance")]
    public double Distance { get; init; }

    [JsonPropertyName("signalStrength")]
    public double SignalStrength { get; init; }

    [JsonPropertyName("signatureClass")]
    public required string SignatureClass { get; init; }

    /// <summary>new — первое открытие статического объекта; repeat — уже открыт; transient — подвижный/временный.</summary>
    [JsonPropertyName("discoveryStatus")]
    public string DiscoveryStatus { get; init; } = "transient";

    [JsonPropertyName("detectedAtUtc")]
    public DateTimeOffset DetectedAtUtc { get; init; }

    [JsonPropertyName("expiresAtUtc")]
    public DateTimeOffset ExpiresAtUtc { get; init; }
}
