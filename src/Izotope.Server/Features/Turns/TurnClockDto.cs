using System.Text.Json.Serialization;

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
}
