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

    /// <summary>Сущности точно в точке (x, y) без усечения лимитом.</summary>
    Task<IReadOnlyList<WorldEntityRecord>> FindAtAsync(
        long x,
        long y,
        CancellationToken ct = default) =>
        FindNearbyAsync(x, y, 0, int.MaxValue, ct);

    /// <summary>Балансы всех 58 веществ сущности в леджере.</summary>
    Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
        long entityId,
        CancellationToken ct = default);

    /// <summary>ID основного корабля активного игрока-владельца; null, если игрока нет.</summary>
    Task<long?> FindPlayerShipIdAsync(long controllerPlayerId, CancellationToken ct = default) =>
        Task.FromResult<long?>(null);

    /// <summary>Есть ли сущности, ссылающиеся на эту как на родителя (parent_entity_id).</summary>
    Task<bool> HasChildrenAsync(long entityId, CancellationToken ct = default) =>
        Task.FromResult(false);

    /// <summary>Видна ли сущность контроллеру (своя или открытая в тумане войны).</summary>
    Task<bool> IsEntityVisibleAsync(long entityId, long controllerPlayerId, CancellationToken ct = default) =>
        Task.FromResult(false);
}
