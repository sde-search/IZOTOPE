using Izotope.Core.Blueprints;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;

namespace Izotope.Server.Services;

/// <summary>Общие правила доступа к своим сущностям и проверки свойства скорости (Issue #3).</summary>
public static class OwnedEntityRules
{
    public static bool TryParseEntityId(string? raw, out long entityId)
    {
        entityId = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        if (!ulong.TryParse(raw.Trim(), out var requested)
            || requested == 0
            || requested > (ulong)long.MaxValue)
            return false;
        entityId = (long)requested;
        return true;
    }

    public static bool HasAccess(WorldEntityRecord? entity, long entityId, AuthenticatedPlayer player) =>
        entity != null && (entityId == player.ShipEntityId || entity.ControllerPlayerId == player.PlayerId);

    public static IResult? CheckAccess(WorldEntityRecord? entity, long entityId, AuthenticatedPlayer player)
    {
        if (entity == null)
            return Results.NotFound(new { error = "Сущность не найдена." });
        if (!HasAccess(entity, entityId, player))
            return Results.Json(new { error = "Нет доступа к сущности." }, statusCode: 403);
        return null;
    }

    public static async Task<(WorldEntityRecord? Entity, IResult? Error)> ResolveAsync(
        string? rawEntityId,
        AuthenticatedPlayer player,
        WorldRepository world,
        CancellationToken ct)
    {
        var entityId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(rawEntityId)
            && !TryParseEntityId(rawEntityId, out entityId))
            return (null, Results.BadRequest(new { error = "entityId: нужен EntityId строкой." }));

        var entity = await world.GetEntityWithSlotsAsync(entityId, ct);
        var error = CheckAccess(entity, entityId, player);
        return (error == null ? entity : null, error);
    }

    public static IReadOnlyList<GameProperty> Attached(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }

        return result;
    }

    public static bool HasSpeedProperty(
        IReadOnlyList<GameProperty> properties,
        MechanicRegistry? mechanics) =>
        ShipStatsProvider.SpeedPropertyOf(properties, mechanics) != null;

    public static bool HasSpeedProperty(
        WorldEntityRecord entity,
        PropertyFileStore properties,
        MechanicRegistry? mechanics) =>
        HasSpeedProperty(Attached(entity, properties.Catalog()), mechanics);
}
