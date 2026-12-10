using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Izotope.Server.Models;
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
            WorldRepository? world,
            WorldEventRepository? events,
            PlayerRepository? players,
            TurnStateRepository? turns,
            TigerBeetleLedgerService? ledger,
            EffectExecutor effects,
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

            var entity = await world.GetEntityWithSlotsAsync(player.ShipEntityId, ct);
            if (entity == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var catalog = properties.Catalog();
            var property = entity.Properties
                .Select(id => catalog.GetValueOrDefault(id))
                .FirstOrDefault(candidate => candidate != null
                    && string.Equals(candidate.Reader, mechanic.Key, StringComparison.Ordinal));
            if (property == null)
                return Results.BadRequest(new { error = $"У корабля нет свойства механики '{mechanic.Key}'" });

            var turn = turns == null ? 0 : await turns.GetCurrentTurnAsync(ct);
            var fields = req.Fields ?? new Dictionary<string, string>();
            var errors = Validate(command, fields);
            if (errors.Count > 0)
                return Results.BadRequest(new { error = errors[0], errors });

            var runtime = new MechanicRuntimeContext
            {
                Context = MechanicContextBuilder.Build(entity, property),
                EntityId = new EntityId((ulong)entity.Id),
                BlueprintId = entity.BlueprintId,
                StateJson = MechanicContextBuilder.ReadState(entity.State, mechanic.Key),
                Turn = turn,
                World = new WorldView(world),
            };
            var commandContext = new MechanicCommandContext
            {
                Runtime = runtime,
                Actor = new EntityId((ulong)player.PlayerId),
                Fields = fields,
            };

            var effectContext = new EffectContext
            {
                Turn = runtime.Turn,
                World = world,
                Events = events,
                Players = players,
                Ledger = ledger,
            };
            var list = command.Execute(commandContext);
            await effects.ExecuteAsync(list, effectContext, ct);

            return Results.Ok(new
            {
                mechanic = mechanic.Key,
                applied = list.Count,
                playerKeys = effectContext.CreatedPlayerKeys,
            });
        });

        return app;
    }

    public static IReadOnlyList<string> Validate(ICommandMechanic mechanic, IReadOnlyDictionary<string, string> fields)
    {
        var errors = new List<string>();
        foreach (var field in mechanic.CommandSchema)
        {
            fields.TryGetValue(field.Name, out var value);
            if (string.IsNullOrWhiteSpace(value))
            {
                if (field.Required)
                    errors.Add($"Поле «{field.Title}» обязательно.");
                continue;
            }

            switch (field.Kind)
            {
                case CommandFieldKind.Number when !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _):
                    errors.Add($"Поле «{field.Title}»: нужно целое число.");
                    break;
                case CommandFieldKind.Entity when !ulong.TryParse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужен EntityId.");
                    break;
                case CommandFieldKind.Ledger when !uint.TryParse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужен LedgerId.");
                    break;
            }
        }

        return errors;
    }
}
