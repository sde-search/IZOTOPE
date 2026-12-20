namespace Izotope.Server.Realtime;

/// <summary>Совместимый расчёт online/offline антенны по turn и UTC.</summary>
public static class AntennaTiming
{
    public static bool IsOnline(
        long offlineUntilTurn,
        DateTimeOffset? offlineUntilUtc,
        long currentTurn,
        DateTimeOffset nowUtc) =>
        offlineUntilUtc.HasValue
            ? nowUtc >= offlineUntilUtc.Value
            : currentTurn >= offlineUntilTurn;

    public static DateTimeOffset? NextOfflineUtc(SimulationOptions? options, DateTimeOffset nowUtc)
    {
        if (options != null && !string.Equals(options.SimulationMode, "realtime", StringComparison.OrdinalIgnoreCase))
            return null;
        return nowUtc.AddSeconds(Math.Max(1, options?.AntennaSwitchSeconds ?? 30));
    }
}
