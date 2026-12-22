using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Определяет планету-якорь для статической постройки, созданной на планете или на привязанной к ней станции.</summary>
internal static class AnchorResolver
{
    public static async Task<AnchorSpec?> ResolveAsync(
        WorldRepository world,
        BuildEntityEffect build,
        WorldEntityRecord entity,
        CancellationToken ct)
    {
        if (EntityTemplates.HasCapability(entity.TemplateName, EntityCapabilities.CanMove))
            return null;

        WorldEntityRecord? parent = build.Parent is { } parentId
            ? await world.GetEntityWithSlotsAsync(checked((long)parentId.Value), ct)
            : null;

        if (parent != null && MiningMath.IsPlanet(parent.TemplateName))
            return Valid(new AnchorSpec(parent.Id, entity.X - parent.X, entity.Y - parent.Y));

        if (parent != null
            && AnchorStateJson.TryRead(parent.State, out var parentAnchor)
            && parentAnchor != null)
        {
            return Valid(new AnchorSpec(
                parentAnchor.EntityId,
                parentAnchor.Dx + (entity.X - parent.X),
                parentAnchor.Dy + (entity.Y - parent.Y)));
        }

        var at = await world.FindAtAsync(entity.X, entity.Y, ct);
        var planet = at.FirstOrDefault(candidate => MiningMath.IsPlanet(candidate.TemplateName));
        if (planet == null)
        {
            // Свободная точка рядом с планетой (например, обход коллизии при постройке):
            // ищем планету-якорь в малом радиусе, чтобы постройка не отстала от орбиты.
            var nearby = await world.FindNearbyAsync(entity.X, entity.Y, 64, 8, ct);
            planet = nearby.FirstOrDefault(candidate => MiningMath.IsPlanet(candidate.TemplateName));
        }

        return planet == null
            ? null
            : Valid(new AnchorSpec(planet.Id, entity.X - planet.X, entity.Y - planet.Y));
    }

    private static AnchorSpec? Valid(AnchorSpec anchor) => anchor.IsValid ? anchor : null;
}
