namespace Izotope.Core.Storage;

public interface IPlayerEventRepository
{
    Task AppendAsync(long playerId, long turn, string kind, string message, CancellationToken ct = default);
    Task AppendByShipAsync(long shipEntityId, long turn, string kind, string message, CancellationToken ct = default);
    Task<IReadOnlyList<PlayerEventRecord>> GetAsync(long playerId, int limit = 200, CancellationToken ct = default);
}

public sealed class PlayerEventRecord
{
    public long Id { get; init; }
    public long PlayerId { get; init; }
    public long Turn { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}