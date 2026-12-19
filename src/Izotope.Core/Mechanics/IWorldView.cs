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

    /// <summary>Ближайшая разрешённая цель в радиусе (0 — без ограничения радиуса).</summary>
    async Task<WorldEntityRecord?> FindNearestAllowedTargetAsync(
        long minerId,
        long x,
        long y,
        long radius,
        string targetFilter,
        long? minerControllerId,
        CancellationToken ct = default)
    {
        var candidates = await FindNearbyAsync(
            x,
            y,
            radius > 0 ? radius : long.MaxValue / 8,
            256,
            ct);

        WorldEntityRecord? best = null;
        var bestDistance = UInt128.Zero;
        foreach (var candidate in candidates)
        {
            if (candidate.Id == minerId)
                continue;
            if (!MiningMath.IsAllowedTarget(
                    targetFilter,
                    candidate.TemplateName,
                    candidate.ControllerPlayerId,
                    minerControllerId))
                continue;

            var distance = MiningMath.DistanceSquared(x, y, candidate.X, candidate.Y);
            if (best == null
                || distance < bestDistance
                || (distance == bestDistance && candidate.Id < best.Id))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Балансы всех 58 веществ сущности в TigerBeetle.</summary>
    Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
        long entityId,
        CancellationToken ct = default);

    /// <summary>ID основного корабля активного игрока-владельца; null, если игрока нет.</summary>
    Task<long?> FindPlayerShipIdAsync(long controllerPlayerId, CancellationToken ct = default) =>
        Task.FromResult<long?>(null);
}
