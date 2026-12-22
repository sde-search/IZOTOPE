using System.Globalization;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Radar;

internal static partial class PolarRadarContacts
{
    private static async Task AddMotionAsync(
        List<PolarContactDto> result,
        IReadOnlyDictionary<long, (long VxMicroPerSec, long VyMicroPerSec)> ownVelocities,
        WorldRepository? world,
        long observerX,
        long observerY,
        long simSeconds,
        DateTimeOffset motionValidUntilUtc,
        (long VxMicroPerSec, long VyMicroPerSec) observerVelocity,
        CancellationToken ct)
    {
        if (world == null || result.Count == 0)
            return;

        var ids = result
            .Select(contact => long.TryParse(contact.EntityId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id > 0)
            .Distinct()
            .ToList();
        if (ids.Count == 0)
            return;

        var entities = new Dictionary<long, WorldEntityRecord>();
        foreach (var entity in await world.GetMotionRowsByIdsAsync(ids, ct))
            entities[entity.Id] = entity;
        var velocities = await RadarMotionResolver.ResolveManyAsync(
            world, entities, ownVelocities, simSeconds, ct);

        var observerMoving = observerVelocity.VxMicroPerSec != 0 || observerVelocity.VyMicroPerSec != 0;
        for (var i = 0; i < result.Count; i++)
        {
            var contact = result[i];
            // Неизвестный пассивный контакт не получает прогноз движения (туман войны).
            if (contact.Source == "passive"
                && string.Equals(contact.Kind, "unknown", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!long.TryParse(contact.EntityId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                || !entities.TryGetValue(id, out var entity))
                continue;

            var targetVelocity = velocities.GetValueOrDefault(id);
            long? orbitRadius = null;
            long? orbitPeriodSeconds = null;
            if (OrbitStateJson.TryRead(entity.State, out var orbit) && orbit != null)
            {
                orbitRadius = orbit.Radius;
                orbitPeriodSeconds = (long)orbit.PeriodTurns * OrbitMath.SecondsPerGameHour;
            }

            var targetMoving = targetVelocity.VxMicroPerSec != 0 || targetVelocity.VyMicroPerSec != 0;
            if (!targetMoving && !observerMoving)
                continue;

            var relativeVx = targetVelocity.VxMicroPerSec - observerVelocity.VxMicroPerSec;
            var relativeVy = targetVelocity.VyMicroPerSec - observerVelocity.VyMicroPerSec;
            var (bearingRate, distanceRate) = PolarMotionMath.RelativeRates(
                entity.X - observerX, entity.Y - observerY, relativeVx, relativeVy);
            result[i] = contact with
            {
                BearingRateMicroDegPerSec = bearingRate,
                DistanceRateMicroUnitsPerSec = distanceRate,
                MotionValidUntilUtc = motionValidUntilUtc,
                OrbitRadius = orbitRadius,
                OrbitPeriodSeconds = orbitPeriodSeconds,
            };
        }
    }
}
