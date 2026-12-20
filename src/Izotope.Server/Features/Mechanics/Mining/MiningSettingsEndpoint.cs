using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Настройки добычи экземпляра: PUT /api/mechanics/mining/settings.</summary>
public static partial class MiningSettingsEndpoint
{
    [EndpointMapIgnore]
    public static IEndpointRouteBuilder MapMiningSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/mechanics/mining/settings", async (
            MiningSettingsRequest req,
            HttpContext http,
            WorldRepository? world,
            PropertyFileStore? properties,
            IWorldView? worldView,
            EntityCommandGate gate,
            IRealtimeBuffer realtime,
            TurnStateRepository? turns,
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            if (!MiningEndpoints.TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (!MiningEndpoints.HasRequiredServices(world, properties, worldView))
                return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
            if (!HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var hasSubstance = req.Substance.ValueKind != JsonValueKind.Undefined;
            var requestError = ValidateRequest(req.Enabled, hasSubstance);
            if (requestError != null)
                return requestError;

            uint? requestedSubstance = null;
            if (hasSubstance && !TryReadSubstance(req.Substance, out requestedSubstance, out var subError))
                return Results.BadRequest(new { error = subError });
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

            string? targetKey = null;
            if (hasSubstance)
            {
                // Issue: mining-port — сброс вещества только у канала key
                var targetError = ResolveSubstanceTarget(requestedSubstance, req.Key, keys, out targetKey);
                if (targetError != null)
                    return targetError;
            }

            var states = BuildStates(
                entity!, keys, req.Enabled, hasSubstance, requestedSubstance, targetKey);
            await world.UpdateMechanicStatesAsync(
                entity!.Id,
                states.ToDictionary(entry => entry.Key, entry => entry.Json, StringComparer.Ordinal),
                ct);

            var parsed = states.ToDictionary(
                entry => entry.Key,
                entry => MiningStateJson.Parse(entry.Json),
                StringComparer.Ordinal);
            var turn = turns != null ? await turns.GetCurrentTurnAsync(ct) : 0;
            var enabled = parsed.Values.All(state => state.Enabled);
            if (tracker != null)
            {
                if (enabled && keys.Count > 0)
                    tracker.Add(entity.Id, ActiveFlags.Mining);
                else
                    tracker.Remove(entity.Id, ActiveFlags.Mining);
            }

            realtime.Enqueue(
                RealtimeStreams.Entity(entity!.Id),
                turn,
                RealtimeEventTypes.MechanicUpdated,
                new MechanicUpdatedPayload
                {
                    EntityId = entity.Id.ToString(CultureInfo.InvariantCulture),
                    MechanicKey = "mining",
                    Turn = turn,
                    Status = "updated",
                    Enabled = enabled,
                    Keys = keys,
                    Substances = parsed.ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value.SelectedSubstance,
                        StringComparer.Ordinal),
                });
            return Results.Ok(new
            {
                entityId = entity.Id.ToString(CultureInfo.InvariantCulture),
                enabled = enabled,
                keys,
                substances = parsed.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.SelectedSubstance,
                    StringComparer.Ordinal),
            });
        });

        return app;
    }
}
