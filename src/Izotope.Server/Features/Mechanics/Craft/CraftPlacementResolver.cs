using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Выбор координат и родителя для результата производства.</summary>
internal static class CraftPlacementResolver
{
    public sealed record PlacementResult(
        bool Success,
        long X,
        long Y,
        EntityId? Parent,
        string? Error = null)
    {
        public static PlacementResult Ok(long x, long y, EntityId? parent) =>
            new(true, x, y, parent);

        public static PlacementResult Fail(string error) =>
            new(false, 0, 0, null, error);
    }

    public static async Task<PlacementResult> ResolveAsync(
        MechanicRuntimeContext runtime,
        WorldEntityRecord station,
        string category,
        CancellationToken ct)
    {
        var stationId = runtime.EntityId;
        var atStation = await runtime.World.FindAtAsync(station.X, station.Y, ct);

        if (CraftCargo.IsShip(station.TemplateName))
            return await FindNearbyAsync(runtime, station.X, station.Y, stationId, ct);

        if (string.Equals(category, "Planet", StringComparison.Ordinal)
            && (MiningMath.IsPlanet(station.TemplateName)
                || atStation.Any(entity => MiningMath.IsPlanet(entity.TemplateName))))
        {
            return await FindNearbyAsync(runtime, station.X, station.Y, stationId, ct);
        }

        if (string.Equals(category, "Star", StringComparison.Ordinal)
            && (MiningMath.IsStar(station.TemplateName)
                || atStation.Any(entity => MiningMath.IsStar(entity.TemplateName))))
        {
            return await FindNearbyAsync(runtime, station.X, station.Y, stationId, ct);
        }

        // База на планете/звезде строится в точке станции: планета или звезда там —
        // законный якорь, а не коллизия. Корабль или чужая база в той же точке — коллизия.
        if (string.Equals(category, "Base", StringComparison.Ordinal))
        {
            var atStationBlocked = atStation.Any(entity =>
                (ulong)entity.Id != stationId.Value
                && !MiningMath.IsPlanet(entity.TemplateName)
                && !MiningMath.IsStar(entity.TemplateName));
            return atStationBlocked
                ? await FindNearbyAsync(runtime, station.X, station.Y, stationId, ct)
                : PlacementResult.Ok(station.X, station.Y, stationId);
        }

        if (await IsBlockedAsync(runtime, stationId, station.X, station.Y, ct))
            return await FindNearbyAsync(runtime, station.X, station.Y, stationId, ct);

        return PlacementResult.Ok(station.X, station.Y, stationId);
    }

    private static async Task<PlacementResult> FindNearbyAsync(
        MechanicRuntimeContext runtime,
        long x,
        long y,
        EntityId stationId,
        CancellationToken ct)
    {
        try
        {
            var point = await CraftPlacement.NearestFreeAsync(
                x,
                y,
                true,
                (candidateX, candidateY) =>
                    IsBlockedAsync(runtime, stationId, candidateX, candidateY, ct));
            return PlacementResult.Ok(point.X, point.Y, null);
        }
        catch (InvalidOperationException ex)
        {
            return PlacementResult.Fail(ex.Message);
        }
    }

    /// <summary>Точка занята любой другой сущностью, кроме самой станции-родителя.</summary>
    private static async Task<bool> IsBlockedAsync(
        MechanicRuntimeContext runtime,
        EntityId stationId,
        long x,
        long y,
        CancellationToken ct)
    {
        var at = await runtime.World.FindAtAsync(x, y, ct);
        return at.Any(entity => (ulong)entity.Id != stationId.Value);
    }
}
