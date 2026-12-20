using System.Text.Json;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Antenna;

/// <summary>
/// Задел антенны: GET /api/antenna/status, POST /api/antenna/mode.
/// Дальность и перехват не считаются.
/// </summary>
public static class AntennaEndpoint
{
    private static readonly HashSet<string> Modes = new(StringComparer.Ordinal)
    {
        "silence", "receive", "transmit", "radar-passive", "radar-active",
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static IEndpointRouteBuilder MapAntennaEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/antenna/status", async (
            HttpContext http,
            string? entityId,
            AntennaRepository repo,
            TurnStateRepository turns,
            WorldRepository? world,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var targetId = player.ShipEntityId;
            if (!string.IsNullOrWhiteSpace(entityId))
            {
                if (world == null)
                    return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
                var (entity, error) = await OwnedEntityRules.ResolveAsync(entityId, player, world, ct);
                if (error != null)
                    return error;
                targetId = entity!.Id;
            }

            var (mode, until) = await repo.GetAsync(targetId);
            var turn = await turns.GetCurrentTurnAsync();
            return Results.Ok(Status(mode, until, turn));
        });

        app.MapPost("/api/antenna/mode", async (
            HttpContext http,
            AntennaModeRequest req,
            AntennaRepository repo,
            NavigationRepository navRepo,
            TurnStateRepository turns,
            PlayerEventRepository eventsRepo,
            AntennaIdempotencyMemory memory,
            EntityCommandGate gate,
            WorldRepository? world,
            IRealtimeBuffer realtime,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(idem))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            if (memory.TryGet(idem, out var status, out var body))
                return Results.Text(body, "application/json", statusCode: status);

            if (!Modes.Contains(req.Mode))
                return Remember(memory, idem, 400, new { error = "Неизвестный режим" });

            var targetId = player.ShipEntityId;
            if (!string.IsNullOrWhiteSpace(req.EntityId))
            {
                if (world == null)
                    return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
                var (entity, error) = await OwnedEntityRules.ResolveAsync(req.EntityId, player, world, ct);
                if (error != null)
                    return error;
                targetId = entity!.Id;
            }

            using var lease = await gate.AcquireAsync(targetId, ct);
            var nav = await navRepo.GetFullStatusAsync(targetId);
            if (nav != null && nav.Mode != "idle" && FuelPhysics.IsDuplexMode(req.Mode))
            {
                return Remember(memory, idem, 409, new
                {
                    error = "Одновременный приём и передача (radar-active) доступны только на стоянке. В полёте выберите silence, receive или transmit.",
                });
            }

            var turn = await turns.GetCurrentTurnAsync();
            var until = turn + 1;
            await repo.SetAsync(targetId, req.Mode, until);
            await eventsRepo.AppendAsync(
                player.PlayerId,
                turn,
                "antenna",
                $"Антенна переключена в режим «{req.Mode}» (перестройка до хода #{until})");
            realtime.Enqueue(
                RealtimeStreams.Entity(targetId),
                turn,
                RealtimeEventTypes.AntennaUpdated,
                RealtimePayloadBuilder.BuildAntennaUpdated(
                    targetId, req.Mode, until, turn));
            return Remember(memory, idem, 200, Status(req.Mode, until, turn));
        });

        return app;
    }

    private static object Status(string mode, long until, long turn) => new
    {
        mode,
        offlineUntilTurn = until,
        online = turn >= until,
        currentTurn = turn,
        range = 0,
        beam = 0,
        sketch = true,
    };

    private static IResult Remember(AntennaIdempotencyMemory memory, string key, int status, object payload)
    {
        var body = JsonSerializer.Serialize(payload, Json);
        memory.Remember(key, status, body);
        return Results.Text(body, "application/json", statusCode: status);
    }
}
