namespace Izotope.Core.Storage;

public interface IPlayerRepository
{
    Task ClearAllAsync(CancellationToken ct = default);
    Task CreateAsync(long id, string displayName, long shipEntityId, string keyHash, string keyPrefix, CancellationToken ct = default);
    Task<PlayerRecord?> GetByKeyHashAsync(string keyHash, CancellationToken ct = default);
    Task<PlayerRecord?> GetByIdAsync(long playerId, CancellationToken ct = default);
}

public sealed class PlayerRecord
{
    public long Id { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public long ShipEntityId { get; init; }
    public string KeyHash { get; init; } = string.Empty;
    public string KeyPrefix { get; init; } = string.Empty;
    public bool IsActive { get; init; } = true;
}