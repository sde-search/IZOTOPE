namespace Izotope.Server.Realtime;

/// <summary>Рассылка Real-Time событий клиентам SignalR.</summary>
public interface IRealtimeDispatcher
{
    Task DispatchAsync(IReadOnlyList<PendingRealtimeEvent> events, CancellationToken ct = default);

    Task DispatchTickBundleAsync(
        TickBundleMeta meta,
        IReadOnlyList<PendingRealtimeEvent> events,
        CancellationToken ct = default);
}
