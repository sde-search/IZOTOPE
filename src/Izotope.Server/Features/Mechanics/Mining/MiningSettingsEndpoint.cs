using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Тумблер добычи экземпляра: PUT /api/mechanics/mining/settings.</summary>
public static class MiningSettingsEndpoint
{
    public static IEndpointRouteBuilder MapMiningSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/mechanics/mining/settings", async (
            MiningSettingsRequest req,
            HttpContext http,
            WorldRepository? world,
            PropertyFileStore? properties,
            IWorldView? worldView,
            EntityCommandGate gate,
            CancellationToken ct) =>
        {
            if (!MiningEndpoints.TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (!MiningEndpoints.HasRequiredServices(world, properties, worldView))
                return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
            if (!HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            var enabledError = ValidateEnabled(req.Enabled);
            if (enabledError != null)
                return enabledError;
            var enabled = req.Enabled!.Value;
            if (!MiningEndpoints.TryResolveEntityId(req.EntityId, player.ShipEntityId, out var entityId))
                return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });

            var entity = await world!.GetEntityWithSlotsAsync(entityId, ct);
            var denied = MiningEndpoints.CheckEntityAccess(entityId, player, entity);
            if (denied != null)
                return denied;

            using var lease = await gate.AcquireAsync(entityId, ct);
            entity = await world.GetEntityWithSlotsAsync(entityId, ct);
            denied = MiningEndpoints.CheckEntityAccess(entityId, player, entity);
            if (denied != null)
                return denied;

            var attached = Attached(entity!, properties!.Catalog());
            var keys = MiningKeys(attached);
            if (keys.Count == 0)
                return Results.BadRequest(new { error = "У сущности нет свойства механики 'mining'" });

            var states = BuildEnabledStates(entity!, keys, enabled)
                .ToDictionary(entry => entry.Key, entry => entry.Json, StringComparer.Ordinal);
            await world.UpdateMechanicStatesAsync(entity!.Id, states, ct);

            return Results.Ok(new
            {
                entityId = entity!.Id.ToString(CultureInfo.InvariantCulture),
                enabled,
                keys,
            });
        });

        return app;
    }

    public static bool HasIdempotencyKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    public static IResult? ValidateEnabled(bool? enabled) =>
        enabled is null
            ? Results.BadRequest(new { error = "enabled: нужно true или false" })
            : null;

    public static List<GameProperty> Attached(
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

    public static IReadOnlyList<string> MiningKeys(IReadOnlyList<GameProperty> attached)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in attached)
        {
            var normalized = PropertyRules.NormalizeKey(property.Reader);
            for (var tier = 1; tier <= 3; tier++)
            {
                var key = MiningSettings.KeyForTier(tier);
                if (!string.Equals(normalized, key, StringComparison.Ordinal))
                    continue;
                if (seen.Add(key))
                    keys.Add(key);
                break;
            }
        }

        return keys;
    }

    public static IReadOnlyList<(string Key, string Json)> BuildEnabledStates(
        WorldEntityRecord entity,
        IReadOnlyList<string> keys,
        bool enabled)
    {
        var result = new List<(string Key, string Json)>(keys.Count);
        foreach (var key in keys)
        {
            var state = MiningStateJson.Parse(MechanicContextBuilder.ReadState(entity.State, key));
            var updated = state with { Enabled = enabled };
            result.Add((key, MiningStateJson.Serialize(updated)));
        }

        return result;
    }
}
