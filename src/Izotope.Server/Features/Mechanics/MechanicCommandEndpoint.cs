using Izotope.Core.Storage;
using System.Globalization;
using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Mechanics;

/// <summary>Общий API механик: схемы и выполнение команд.</summary>
public static class MechanicCommandEndpoint
{
    public static IEndpointRouteBuilder MapMechanicCommandEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics", (MechanicRegistry registry) =>
            Results.Ok(registry.Describe()));

        app.MapPost("/api/mechanics/{key}/execute", async (
            string key,
            MechanicCommandRequest req,
            HttpContext http,
            MechanicRegistry registry,
            PropertyFileStore properties,
            BlueprintCatalogProvider blueprints,
            WorldRepository? world,
            WorldEventRepository? events,
            PlayerRepository? players,
            TurnStateRepository? turns,
            ILedgerService? ledger,
            NavigationRepository? navigation,
            AntennaRepository? antennaRepo,
            ShipStatsProvider? shipStats,
            ShipFuelProfile? fuelProfile,
            EffectExecutor effects,
            EntityCommandGate gate,
            IRealtimeBuffer realtime,
            ActiveEntityTracker? tracker,
            SpatialGrid? grid,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();
            if (world == null)
                return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            var mechanic = registry.Find(key);
            if (mechanic is not ICommandMechanic command)
                return Results.NotFound(new { error = $"Механика '{key}' не найдена" });

            var builderId = player.ShipEntityId;
            if (!string.IsNullOrWhiteSpace(req.EntityId))
            {
                if (!ulong.TryParse(req.EntityId, out var requested)
                    || requested == 0
                    || requested > (ulong)long.MaxValue)
                {
                    return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });
                }

                builderId = (long)requested;
            }

            // Захват на всю операцию «прочитать состояние → посчитать эффекты → применить»:
            // двойной клик или два игрока не пройдут проверку state.Order == null одновременно.
            using var lease = await gate.AcquireAsync(builderId, ct);
            var entity = await world.GetEntityWithSlotsAsync(builderId, ct);
            if (entity == null)
                return Results.NotFound(new { error = "Строитель не найден" });
            if (builderId != player.ShipEntityId && entity.ControllerPlayerId != player.PlayerId)
                return Results.Json(new { error = "Нет доступа к сущности." }, statusCode: 403);

            var catalog = properties.Catalog();
            var property = entity.Properties
                .Select(id => catalog.GetValueOrDefault(id))
                .FirstOrDefault(candidate => candidate != null
                    && string.Equals(
                        Izotope.Core.Blueprints.PropertyRules.NormalizeKey(candidate.Reader),
                        mechanic.Key,
                        StringComparison.Ordinal));
            if (property == null)
                return Results.BadRequest(new { error = $"У строителя нет свойства механики '{mechanic.Key}'" });

            var rawFields = req.Fields ?? new Dictionary<string, JsonElement>();
            var errors = MechanicCommandValidation.Validate(command, rawFields);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var turn = turns == null ? 0 : await turns.GetCurrentTurnAsync(ct);
            var blueprintView = await blueprints.LoadAsync(ct);
            var runtime = new MechanicRuntimeContext
            {
                Context = MechanicContextBuilder.Build(
                    entity, property, catalog, Izotope.Core.Mechanics.Randomizer.Default,
                    (ulong)entity.Id),
                EntityId = new EntityId((ulong)entity.Id),
                BlueprintId = entity.BlueprintId,
                StateJson = MechanicContextBuilder.ReadState(entity.State, mechanic.Key),
                Turn = turn,
                World = new WorldView(world, ledger),
                AllProperties = MechanicContextBuilder.ResolveProperties(entity, property, catalog),
                AllCells = MechanicContextBuilder.ReadMaterials(entity.SlotsJson),
                Blueprints = blueprintView,
                Randomizer = Izotope.Core.Mechanics.Randomizer.Default,
                Seed = (ulong)entity.Id,
                SpeedLawKeys = registry.All
                    .Where(mechanic => mechanic is ISpeedLaw)
                    .Select(mechanic => mechanic.Key)
                    .ToList(),
            };

            var commandContext = new MechanicCommandContext
            {
                Runtime = runtime,
                Actor = new EntityId((ulong)player.PlayerId),
                SourceEntity = new EntityId((ulong)player.ShipEntityId),
                Fields = MechanicCommandValidation.ToFields(rawFields),
            };

            var effectContext = new EffectContext
            {
                Turn = runtime.Turn,
                World = world,
                Events = events,
                Players = players,
                Ledger = ledger,
                Navigation = navigation,
            };

            IReadOnlyList<MechanicEffect> list;
            try
            {
                list = command is IAsyncCommandMechanic asyncCommand
                    ? await asyncCommand.ExecuteAsync(commandContext, ct)
                    : command.Execute(commandContext);
            }
            catch (MechanicCommandException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            await effects.ExecuteAsync(list, effectContext, ct);
            if (tracker != null)
            {
                if (key.StartsWith("craft.", StringComparison.Ordinal))
                    tracker.Add(builderId, ActiveFlags.Craft);
                else if (string.Equals(key, "construction", StringComparison.Ordinal))
                    tracker.Add(builderId, ActiveFlags.Construction);
                foreach (var effect in list)
                {
                    if (effect is DeleteEntityEffect deleted)
                    {
                        tracker.Set(checked((long)deleted.Entity.Value), ActiveFlags.None);
                        grid?.Remove(checked((long)deleted.Entity.Value));
                    }
                }
            }

            if (grid != null)
            {
                foreach (var effect in list)
                {
                    if (effect is BuildEntityEffect build
                        && effectContext.CreatedEntities.TryGetValue(effect, out var createdId))
                        grid.Upsert(createdId, build.X, build.Y, build.Category);
                }
            }

            await EmitRealtimeAsync(
                key, mechanic.Key, builderId, turn, list, effectContext, realtime,
                world, ledger, properties, shipStats, fuelProfile, navigation, antennaRepo, ct);

            return Results.Ok(new
            {
                mechanic = mechanic.Key,
                entityId = builderId.ToString(CultureInfo.InvariantCulture),
                applied = list.Count,
                playerKeys = effectContext.CreatedPlayerKeys,
            });
        });

        return app;
    }

    private static async Task EmitRealtimeAsync(
        string commandKey,
        string mechanicKey,
        long builderId,
        long turn,
        IReadOnlyList<MechanicEffect> effects,
        EffectContext effectContext,
        IRealtimeBuffer realtime,
        WorldRepository world,
        ILedgerService? ledger,
        PropertyFileStore properties,
        ShipStatsProvider? shipStats,
        ShipFuelProfile? fuelProfile,
        NavigationRepository? navigation,
        AntennaRepository? antennaRepo,
        CancellationToken ct)
    {
        var stream = RealtimeStreams.Entity(builderId);
        var entityId = builderId.ToString(CultureInfo.InvariantCulture);
        if (string.Equals(commandKey, "tank", StringComparison.Ordinal))
        {
            var fuel = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
                builderId, world, ledger, properties, shipStats, fuelProfile,
                navigation, antennaRepo, ct);
            if (fuel != null)
                realtime.Enqueue(stream, turn, RealtimeEventTypes.FuelUpdated, fuel);
        }

        var isCargo = string.Equals(commandKey, "cargo", StringComparison.Ordinal);
        var isCraft = commandKey.StartsWith("craft.", StringComparison.Ordinal);
        var isConstruction = string.Equals(commandKey, "construction", StringComparison.Ordinal);
        if (isCargo || isCraft || isConstruction)
        {
            var cargo = await RealtimeCargoPayloadBuilder.BuildAsync(
                builderId, world, properties, ledger, shipStats, effects, mechanicKey, ct);
            if (cargo != null)
                realtime.Enqueue(stream, turn, RealtimeEventTypes.CargoDelta, cargo);
        }

        if (isCraft || isConstruction)
        {
            realtime.Enqueue(stream, turn, RealtimeEventTypes.MechanicUpdated,
                new MechanicUpdatedPayload
                {
                    EntityId = entityId,
                    MechanicKey = mechanicKey,
                    Turn = turn,
                    AppliedEffects = effects.Count,
                    Status = "updated",
                });
        }

        foreach (var effect in effects)
        {
            if (effect is BuildEntityEffect build
                && effectContext.CreatedEntities.TryGetValue(effect, out var createdId))
            {
                realtime.Enqueue(RealtimeStreams.Entity(createdId), turn,
                    RealtimeEventTypes.EntityLifecycle,
                    new LifecyclePayload
                    {
                        EntityId = createdId.ToString(CultureInfo.InvariantCulture),
                        Action = "created",
                        Turn = turn,
                        BlueprintId = build.BlueprintId,
                        Category = build.Category,
                        DisplayName = build.DisplayName,
                        ParentEntityId = build.Parent?.Value.ToString(CultureInfo.InvariantCulture),
                        ControllerPlayerId = build.ControllerPlayerId?.ToString(CultureInfo.InvariantCulture),
                    });
            }
            else if (effect is DeleteEntityEffect deleted)
            {
                realtime.Enqueue(RealtimeStreams.Entity(checked((long)deleted.Entity.Value)),
                    turn, RealtimeEventTypes.EntityLifecycle,
                    new LifecyclePayload
                    {
                        EntityId = deleted.Entity.Value.ToString(CultureInfo.InvariantCulture),
                        Action = "deleted",
                        Turn = turn,
                    });
            }
        }
    }
}
