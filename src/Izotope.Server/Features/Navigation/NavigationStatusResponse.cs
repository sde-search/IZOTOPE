using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Ответ эндпоинта GET /api/navigation/status.
/// </summary>
public sealed class NavigationStatusResponse
{
    [JsonPropertyName("shipEntityId")]
    public required EntityId ShipEntityId { get; init; }

    [JsonPropertyName("currentX")]
    public long CurrentX { get; init; }

    [JsonPropertyName("currentY")]
    public long CurrentY { get; init; }

    [JsonPropertyName("isInTransit")]
    public bool IsInTransit { get; init; }

    [JsonPropertyName("targetX")]
    public long? TargetX { get; init; }

    [JsonPropertyName("targetY")]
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