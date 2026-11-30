using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Результат выполнения тика(ов).
/// </summary>
public sealed class TickResultDto
{
    [JsonPropertyName("currentTurn")]
    public long CurrentTurn { get; init; }

    [JsonPropertyName("ticksProcessed")]
    public long TicksProcessed { get; init; }

    [JsonPropertyName("shipsMoved")]
    public long ShipsMoved { get; init; }

    [JsonPropertyName("shipsArrived")]
    public long ShipsArrived { get; init; }
}