using Izotope.Core.Mechanics.Ai;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>API механики ai: статус, программа, управление и очистка.</summary>
public static class AiEndpoints
{
    public static IEndpointRouteBuilder MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/ai/status", async (
            HttpContext http,
            string? entityId,
            WorldRepository? world,
            PropertyFileStore? properties,
            GlyphCodec codec,
            CancellationToken ct) =>
        {
            if (!AiEndpointRules.TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (world == null || properties == null)
                return AiEndpointRules.ServicesUnavailable();

            var (entity, error) = await AiEndpointRules.ResolveEntityAsync(entityId, player, world, ct);
            if (error != null)
                return error;

            var attached = AiEndpointRules.Attached(entity!, properties.Catalog());
            var state = AiEndpointRules.LoadState(entity!, codec);
            return Results.Ok(AiStatusDescriber.DescribeStatus(entity!.Id, attached, state));
        });

        app.MapPut("/api/mechanics/ai/program", async (
            AiProgramRequest req,
            HttpContext http,
            WorldRepository? world,
            PropertyFileStore? properties,
            PlayerDiscoveryRepository? discoveryRepo,
            EntityCommandGate gate,
            MechanicRegistry mechanics,
            GlyphCodec codec,
            IRealtimeBuffer realtime,
            TurnStateRepository? turns,
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            if (!AiEndpointRules.TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (world == null || properties == null || discoveryRepo == null)
                return AiEndpointRules.ServicesUnavailable();
            if (!AiEndpointRules.HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var (entity, error) = await AiEndpointRules.ResolveEntityAsync(req.EntityId, player, world, ct);
            if (error != null)
                return error;

            var targetId = entity!.Id;
            using var lease = await gate.AcquireAsync(targetId, ct);
            entity = await world.GetEntityWithSlotsAsync(targetId, ct);
            error = AiEndpointRules.CheckEntityAccess(entity, targetId, player);
            if (error != null)
                return error;

            var attached = AiEndpointRules.Attached(entity!, properties.Catalog());
            if (!AiEndpointRules.HasAiProperty(attached))
                return Results.BadRequest(new { error = "У сущности нет свойства механики 'ai'" });

            var normalized = AiProgramRules.Normalize(req.Program, (x, y) => codec.EncodeStable(x, y));
            var errors = AiProgramRules.Validate(normalized).ToList();
            if (normalized != null && errors.Count == 0)
            {
                errors.AddRange(AiEndpointRules.ValidateFlyToSteps(normalized.Steps, codec));
                if (normalized.Steps.Any(step => string.Equals(step.Type, "fly_to", StringComparison.Ordinal))
                    && !OwnedEntityRules.HasSpeedProperty(attached, mechanics))
                    errors.Add("Шаг fly_to: у сущности нет свойства speed.");
                errors.AddRange(AiEndpointRules.ValidateMineSteps(normalized.Steps, attached));
            }
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var state = AiEndpointRules.LoadState(entity!, codec);
            if (normalized != null)
            {
                var (resolvedProgram, resolveError) = await AiEndpointRules.ResolveFlyToStepsAsync(
                    normalized, state.Program, player, world, discoveryRepo, codec, ct);
                if (resolveError != null)
                    return Results.BadRequest(new { error = resolveError, errors = new[] { resolveError } });
                normalized = resolvedProgram;
            }

            state.Program = normalized;
            state.Enabled = req.Enabled ?? state.Enabled;
            state.StepIndex = 0;
            state.WaitTurns = 0;
            state.StuckTicks = 0;
            state.Status = state.Enabled ? "idle" : "paused";
            state.Message = "";
            state.LastTickTurn = 0;
            await world.UpdateMechanicStateAsync(
                entity!.Id, AiEndpointRules.MechanicKey, AiStateJson.Serialize(state), ct);
            if (tracker != null)
            {
                if (state.Enabled && state.Program != null)
                    tracker.Add(entity.Id, ActiveFlags.Ai);
                else
                    tracker.Remove(entity.Id, ActiveFlags.Ai);
            }

            await EnqueueMechanicUpdatedAsync(realtime, turns, entity.Id, state, ct);

            return Results.Ok(AiStatusDescriber.DescribeStatus(entity.Id, attached, state));
        });

        app.MapPost("/api/mechanics/ai/control", async (
            AiControlRequest req,
            HttpContext http,
            WorldRepository? world,
            PropertyFileStore? properties,
            EntityCommandGate gate,
            GlyphCodec codec,
            IRealtimeBuffer realtime,
            TurnStateRepository? turns,
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            if (!AiEndpointRules.TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (world == null || properties == null)
                return AiEndpointRules.ServicesUnavailable();
            if (!AiEndpointRules.HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var action = (req.Action ?? "").Trim().ToLowerInvariant();
            if (action is not ("pause" or "resume" or "restart"))
                return Results.BadRequest(new { error = "Неизвестное действие: нужно pause, resume или restart." });

            var (entity, error) = await AiEndpointRules.ResolveEntityAsync(req.EntityId, player, world, ct);
            if (error != null)
                return error;

            var targetId = entity!.Id;
            using var lease = await gate.AcquireAsync(targetId, ct);
            entity = await world.GetEntityWithSlotsAsync(targetId, ct);
            error = AiEndpointRules.CheckEntityAccess(entity, targetId, player);
            if (error != null)
                return error;

            var attached = AiEndpointRules.Attached(entity!, properties.Catalog());
            if (!AiEndpointRules.HasAiProperty(attached))
                return Results.BadRequest(new { error = "У сущности нет свойства механики 'ai'" });

            var state = AiEndpointRules.LoadState(entity!, codec);
            switch (action)
            {
                case "pause":
                    state.Enabled = false;
                    state.Status = "paused";
                    state.Message = "Пауза.";
                    break;
                case "resume":
                    if (state.Program != null)
                    {
                        state.Enabled = true;
                        if (state.Status == "paused")
                        {
                            state.Status = "idle";
                            state.Message = "";
                        }
                    }

                    break;
                case "restart":
                    state.Enabled = state.Program != null;
                    state.StepIndex = 0;
                    state.WaitTurns = 0;
                    state.StuckTicks = 0;
                    state.LastTickTurn = 0;
                    state.Status = "idle";
                    state.Message = "";
                    break;
            }

            await world.UpdateMechanicStateAsync(
                entity!.Id, AiEndpointRules.MechanicKey, AiStateJson.Serialize(state), ct);
            if (tracker != null)
            {
                if (state.Enabled && state.Program != null)
                    tracker.Add(entity.Id, ActiveFlags.Ai);
                else
                    tracker.Remove(entity.Id, ActiveFlags.Ai);
            }

            await EnqueueMechanicUpdatedAsync(realtime, turns, entity.Id, state, ct);
            return Results.Ok(AiStatusDescriber.DescribeStatus(entity.Id, attached, state));
        });

        app.MapDelete("/api/mechanics/ai/program", async (
            HttpContext http,
            string? entityId,
            WorldRepository? world,
            PropertyFileStore? properties,
            EntityCommandGate gate,
            IRealtimeBuffer realtime,
            TurnStateRepository? turns,
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            if (!AiEndpointRules.TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (world == null || properties == null)
                return AiEndpointRules.ServicesUnavailable();
            if (!AiEndpointRules.HasIdempotencyKey(http))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var (entity, error) = await AiEndpointRules.ResolveEntityAsync(entityId, player, world, ct);
            if (error != null)
                return error;

            var targetId = entity!.Id;
            using var lease = await gate.AcquireAsync(targetId, ct);
            entity = await world.GetEntityWithSlotsAsync(targetId, ct);
            error = AiEndpointRules.CheckEntityAccess(entity, targetId, player);
            if (error != null)
                return error;

            var attached = AiEndpointRules.Attached(entity!, properties.Catalog());
            if (!AiEndpointRules.HasAiProperty(attached))
                return Results.BadRequest(new { error = "У сущности нет свойства механики 'ai'" });

            await world.UpdateMechanicStateAsync(
                entity!.Id, AiEndpointRules.MechanicKey, AiStateJson.Empty, ct);
            tracker?.Remove(entity.Id, ActiveFlags.Ai);
            var turn = turns != null ? await turns.GetCurrentTurnAsync(ct) : 0;
            realtime.Enqueue(RealtimeStreams.Entity(entity.Id), turn,
                RealtimeEventTypes.MechanicUpdated,
                new MechanicUpdatedPayload
                {
                    EntityId = entity.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    MechanicKey = AiEndpointRules.MechanicKey,
                    Turn = turn,
                    Status = "cleared",
                    Enabled = false,
                });
            return Results.Ok(new
            {
                entityId = AiEndpointRules.EntityIdString(entity.Id),
                cleared = true,
            });
        });

        return app;
    }

    private static async Task EnqueueMechanicUpdatedAsync(
        IRealtimeBuffer realtime,
        TurnStateRepository? turns,
        long entityId,
        AiState state,
        CancellationToken ct)
    {
        var turn = turns != null ? await turns.GetCurrentTurnAsync(ct) : 0;
        realtime.Enqueue(RealtimeStreams.Entity(entityId), turn,
            RealtimeEventTypes.MechanicUpdated,
            new MechanicUpdatedPayload
            {
                EntityId = entityId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                MechanicKey = AiEndpointRules.MechanicKey,
                Turn = turn,
                Status = state.Status,
                Enabled = state.Enabled,
            });
    }
}
