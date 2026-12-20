namespace Izotope.Server.Realtime;

/// <summary>Настройки времени радара: интервал тика и TTL активных эхо.</summary>
public sealed class RadarTimingOptions
{
    public int TickIntervalSeconds { get; init; } = 3600;

    public int EchoTtlTicks { get; init; } = 6;

    public TimeSpan EchoTtl()
    {
        var seconds = Math.Max((long)Math.Max(1, TickIntervalSeconds) * Math.Max(1, EchoTtlTicks), 300L);
        return TimeSpan.FromSeconds(seconds);
    }
}
