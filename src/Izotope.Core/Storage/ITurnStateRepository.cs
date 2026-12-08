namespace Izotope.Core.Storage;

public interface ITurnStateRepository
{
    Task<long> GetCurrentTurnAsync(CancellationToken ct = default);
    Task IncrementTurnAsync(CancellationToken ct = default);
    Task ResetTurnAsync(CancellationToken ct = default);
    Task<DateTimeOffset?> GetNextTickUtcAsync(CancellationToken ct = default);
    Task SetNextTickUtcAsync(DateTimeOffset nextUtc, CancellationToken ct = default);
}