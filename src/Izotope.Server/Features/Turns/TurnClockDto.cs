using System.Text.Json.Serialization;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Статус серверного таймера ходов для отображения на фронтенде.
/// </summary>
public sealed class TurnClockDto
{
    [JsonPropertyName("currentTurn")]
    public long CurrentTurn { get; init; }

    [JsonPropertyName("autoTickEnabled")]
    public bool AutoTickEnabled { get; init; }

    [JsonPropertyName("intervalSeconds")]
    public int IntervalSeconds { get; init; }

    [JsonPropertyName("nextTickUtc")]
    public string? NextTickUtc { get; init; }

    [JsonPropertyName("secondsUntilNextTick")]
    public long SecondsUntilNextTick { get; init; }

    [JsonPropertyName("allowManualTick")]
    public bool AllowManualTick { get; init; }

    [JsonPropertyName("simulationMode")]
    public string SimulationMode { get; init; } = "realtime";

    [JsonPropertyName("dtSeconds")]
    public int DtSeconds { get; init; } = 1;

    [JsonPropertyName("metrics")]
    public TickMetricsSnapshot? Metrics { get; init; }
}
