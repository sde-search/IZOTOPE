namespace Izotope.Server.Realtime;

/// <summary>Метаданные тика для рассылки ReceiveTickBundle.</summary>
public sealed record TickBundleMeta(
    long Turn,
    DateTimeOffset ServerUtc,
    DateTimeOffset? NextTickUtc,
    long TickDurationMs,
    bool? ConservationBalanced)
{
    /// <summary>Добавлять ли clock.tick в world:clock (не чаще раза в 5 секунд).</summary>
    public bool IncludeClock { get; init; } = true;
}
