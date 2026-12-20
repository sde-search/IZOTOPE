using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Выбор ближайшей разрешённой цели добычи (одинаково для тика и статуса).</summary>
internal static class MiningTargetResolver
{
    public static async Task<MiningTargetResolution?> ResolveAsync(
        IWorldView world,
        WorldEntityRecord miner,
        MiningSettings settings,
        long radiusUnits,
        LedgerId? substance,
        CancellationToken ct,
        bool ignoreRadius = false)
    {
        var queryRadius = ignoreRadius ? 0 : radiusUnits;
        // Issue: mining-port — SQL через IMiningTargetLookup, иначе MiningTargetQuery
        var nearest = world is IMiningTargetLookup lookup
            ? await lookup.FindNearestAllowedTargetAsync(
                miner.Id,
                miner.X,
                miner.Y,
                queryRadius,
                settings.Target,
                miner.ControllerPlayerId,
                substance,
                ct)
            : await MiningTargetQuery.FindAsync(
                world,
                miner.Id,
                miner.X,
                miner.Y,
                queryRadius,
                settings.Target,
                miner.ControllerPlayerId,
                substance,
                ct);
        if (nearest == null)
            return null;

        var distance = MiningMath.DistanceUnits(
            miner.X, miner.Y, nearest.X, nearest.Y);
        var factor = MiningMath.DistanceFactorPermille(distance, radiusUnits);
        var inRange = radiusUnits > 0 && distance < radiusUnits;
        return new MiningTargetResolution(
            nearest,
            distance,
            factor,
            inRange);
    }
}
