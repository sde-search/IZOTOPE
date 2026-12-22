using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Ответ эндпоинта GET /api/navigation/status.
/// Координаты — стабильными глифами; сырые поля только для админ-карты (с валидным X-Admin-Key).
/// </summary>
public sealed class NavigationStatusResponse
{
    [JsonPropertyName("shipEntityId")]
    public required EntityId ShipEntityId { get; init; }

    [JsonPropertyName("currentGlyph")]
    public required string CurrentGlyph { get; init; }

    /// <summary>Сырая X (только для админ-ключа; без него поле не сериализуется).</summary>
    [JsonPropertyName("currentX")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CurrentX { get; init; }

    /// <summary>Сырая Y (только для админ-ключа; без него поле не сериализуется).</summary>
    [JsonPropertyName("currentY")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CurrentY { get; init; }

    [JsonPropertyName("isInTransit")]
    public bool IsInTransit { get; init; }

    [JsonPropertyName("targetEntityId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetEntityId { get; init; }

    [JsonPropertyName("targetName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetName { get; init; }

    [JsonPropertyName("planetStatus")]
    public string PlanetStatus { get; init; } = "space";

    [JsonPropertyName("planetId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PlanetId { get; init; }

    [JsonPropertyName("planetName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PlanetName { get; init; }

    [JsonPropertyName("targetGlyph")]
    public string? TargetGlyph { get; init; }

    /// <summary>Сырая цель X (только для админ-ключа; без него поле не сериализуется).</summary>
    [JsonPropertyName("targetX")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? TargetX { get; init; }

    /// <summary>Сырая цель Y (только для админ-ключа; без неё поле не сериализуется).</summary>
    [JsonPropertyName("targetY")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? TargetY { get; init; }

    [JsonPropertyName("speed")]
    public long Speed { get; init; }

    [JsonPropertyName("maxSpeed")]
    public long MaxSpeed { get; init; }

    [JsonPropertyName("speedUnit")]
    public string SpeedUnit { get; init; } = "ед./ч";

    [JsonPropertyName("speedIcon")]
    public string SpeedIcon { get; init; } = "speed";

    [JsonPropertyName("remainingDistance")]
    public required QuantumMass RemainingDistance { get; init; }

    [JsonPropertyName("estimatedTicks")]
    public long EstimatedTicks { get; init; }

    [JsonPropertyName("currentTurn")]
    public long CurrentTurn { get; init; }
}
