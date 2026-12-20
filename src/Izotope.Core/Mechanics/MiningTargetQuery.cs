using Izotope.Core.Constants;
using Izotope.Core.Storage;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Выбор ближайшей цели добычи через общее чтение мира (без SQL-фильтра).
/// </summary>
public static class MiningTargetQuery
{
    // Issue: mining-port — цикл FindNearby + MiningMath вместо метода IWorldView
    public static async Task<WorldEntityRecord?> FindAsync(
        IWorldView world,
        long minerId,
        long x,
        long y,
        long radius,
        string targetFilter,
        long? minerControllerId,
        LedgerId? substance = null,
        CancellationToken ct = default)
    {
        var candidates = await world.FindNearbyAsync(
            x,
            y,
            radius > 0 ? radius : long.MaxValue / 8,
            int.MaxValue,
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
            if (substance is { } needed)
            {
                var balances = await world.GetBalancesAsync(candidate.Id, ct);
                if (balances.GetValueOrDefault(needed) == UInt128.Zero)
                    continue;
            }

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
}
