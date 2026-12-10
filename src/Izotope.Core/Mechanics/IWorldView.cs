using Izotope.Core.Constants;
using Izotope.Core.Storage;

namespace Izotope.Core.Mechanics;

/// <summary>Мир глазами механики: только чтение сущностей и их слотов.</summary>
public interface IWorldView
{
    Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default);

    Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
        long x,
        long y,
        long radius,
        int limit,
        CancellationToken ct = default);

    /// <summary>Балансы всех 58 веществ сущности в TigerBeetle.</summary>
    Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
        long entityId,
        CancellationToken ct = default);
}
