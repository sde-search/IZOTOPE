using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Выбор координат и родителя для результата производства.</summary>
internal static class CraftPlacementResolver
{
    private const long NearbyRadius = 128;
    private const int NearbyLimit = 4096;

    public static async Task<(long X, long Y, EntityId? Parent)> ResolveAsync(
        MechanicRuntimeContext runtime,
        WorldEntityRecord station,
        string category,
        CancellationToken ct)
    {
        var nearby = await runtime.World.FindNearbyAsync(
            station.X,
            station.Y,
            NearbyRadius,
            NearbyLimit,
            ct);

        if (CraftCargo.IsShip(station.TemplateName))
        {
            Func<long, long, bool> blocked = category switch
            {
                "Planet" => (x, y) => HasAt(nearby, x, y, MiningMath.IsPlanet),
                "Star" => (x, y) => HasAt(nearby, x, y, MiningMath.IsStar),
                _ => (x, y) => nearby.Any(entity => entity.X == x && entity.Y == y),
            };
            var point = CraftPlacement.NearestFree(station.X, station.Y, true, blocked);
            return (point.X, point.Y, null);
        }

        if (string.Equals(category, "Planet", StringComparison.Ordinal)
            && (MiningMath.IsPlanet(station.TemplateName)
                || HasAt(nearby, station.X, station.Y, MiningMath.IsPlanet)))
        {
            var point = CraftPlacement.NearestFree(
                station.X,
                station.Y,
                true,
                (x, y) => HasAt(nearby, x, y, MiningMath.IsPlanet));
            return (point.X, point.Y, null);
        }

        if (string.Equals(category, "Star", StringComparison.Ordinal)
            && (MiningMath.IsStar(station.TemplateName)
                || HasAt(nearby, station.X, station.Y, MiningMath.IsStar)))
        {
            var point = CraftPlacement.NearestFree(
                station.X,
                station.Y,
                true,
                (x, y) => HasAt(nearby, x, y, MiningMath.IsStar));
            return (point.X, point.Y, null);
        }

        return (station.X, station.Y, runtime.EntityId);
    }

    private static bool HasAt(
        IReadOnlyList<WorldEntityRecord> nearby,
        long x,
        long y,
        Func<string, bool> predicate) =>
        nearby.Any(entity => entity.X == x && entity.Y == y && predicate(entity.TemplateName));
}
