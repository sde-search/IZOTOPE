using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Ответ RPC PingClockAsync.</summary>
public sealed record ClockPongDto
{
    [JsonPropertyName("clientSentUnixMs")]
    public long ClientSentUnixMs { get; init; }

    [JsonPropertyName("serverUtcMs")]
    public long ServerUtcMs { get; init; }
}
