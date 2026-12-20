namespace Izotope.Server.Realtime;

/// <summary>Метаданные тика для рассылки ReceiveTickBundle.</summary>
public sealed record TickBundleMeta(
    long Turn,
    DateTimeOffset ServerUtc,
    DateTimeOffset? NextTickUtc,
    long TickDurationMs,
    bool? ConservationBalanced);
