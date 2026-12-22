using System.Text.Json;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Glyphs;

/// <summary>
/// Глифы координат и азимут:
/// GET /api/glyphs/self, POST /api/glyphs/course, POST /api/glyphs/heading.
/// </summary>
public static class GlyphEndpoint
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static IEndpointRouteBuilder MapGlyphEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/glyphs/self", async (
            HttpContext http,
            string? entityId,
            NavigationRepository navRepo,
            TurnStateRepository turnRepo,
            ExploredSectorRepository exploredRepo,
            GlyphCodec codec,
            ShipStatsProvider shipStats,
            WorldRepository world,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var (entity, accessError) = await OwnedEntityRules.ResolveAsync(entityId, player, world, ct);
            if (accessError != null)
                return accessError;
            var shipId = entity!.Id;

            var status = await navRepo.GetFullStatusAsync(shipId);
            if (status == null)
                return Results.NotFound(new { error = "Корабль не найден" });

            var turn = await turnRepo.GetCurrentTurnAsync();
            await exploredRepo.MarkExploredAsync(status.X, status.Y, player.PlayerId, turn);

            var inTransit = status.Mode != "idle";
            string? targetGlyph = status.Mode == "target"
                ? codec.EncodeStable(status.TargetX, status.TargetY)
                : null;

            var stats = await shipStats.GetShipStatsAsync(shipId, ct);
            var speed = stats.MaxSpeed;

            UInt128 remainingDistance = UInt128.Zero;
            long estimatedHours = 0;

            if (status.Mode == "target")
            {
                remainingDistance = IntegerMath.Sqrt(WaveGeometry.DistSq(status.X, status.Y, status.TargetX, status.TargetY));
                var remLong = (long)remainingDistance;
                estimatedHours = speed > 0 ? (remLong + speed - 1) / speed : 0;
            }
            else if (status.Mode == "heading")
            {
                estimatedHours = status.RemainingHours ?? 0;
                remainingDistance = new UInt128(0, (ulong)Math.Max(0L, estimatedHours)) * (ulong)speed;
            }

            return Results.Ok(new
            {
                glyph = codec.EncodeStable(status.X, status.Y),
                explored = true,
                inTransit,
                courseMode = status.Mode,
                targetGlyph,
                headingDeg = status.HeadingDeg,
                remainingHours = status.RemainingHours,
                remainingDistance = remainingDistance.ToString(),
                estimatedHours,
                speed,
                maxSpeed = stats.MaxSpeed,
                speedUnit = "ед./ч",
                speedIcon = "speed",
                currentTurn = turn,
            });
        });

        app.MapPost("/api/glyphs/course", async (
            HttpContext http,
            GlyphCourseRequest req,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            TurnStateRepository turnRepo,
            PlayerEventRepository eventsRepo,
            GlyphCodec codec,
            GlyphIdempotencyMemory memory,
            ShipStatsProvider shipStats,
            EntityCommandGate gate,
            WorldRepository world,
            PropertyFileStore properties,
            MechanicRegistry mechanics,
            INotificationService notifications,
            IRealtimeBuffer realtime,
            ActiveEntityTracker? tracker,
            PlayerDiscoveryRepository discoveryRepo,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(idem))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            if (memory.TryGet(idem, out var status, out var body))
                return Results.Text(body, "application/json", statusCode: status);

            var target = await ResolveControllableAsync(
                req.EntityId, player, world, properties, mechanics, ct);
            if (target.Error != null)
                return Remember(memory, idem, target.Status, target.Error);
            var shipId = target.Entity!.Id;

            using var lease = await gate.AcquireAsync(shipId, ct);
            var statusRow = await navRepo.GetFullStatusAsync(shipId);
            if (statusRow == null)
                return Remember(memory, idem, 404, new { error = "Корабль не найден" });

            if (statusRow.Mode != "idle")
                return Remember(memory, idem, 409, new { error = "Корабль уже в пути, смена курса невозможна" });

            long goalX;
            long goalY;
            long? targetEntityId = null;
            if (!string.IsNullOrWhiteSpace(req.TargetEntityId))
            {
                if (!OwnedEntityRules.TryParseEntityId(req.TargetEntityId, out var parsedTarget))
                    return Remember(memory, idem, 400, new { error = "targetEntityId: нужен EntityId строкой." });
                var targetEntity = await world.GetEntityWithSlotsAsync(parsedTarget, ct);
                if (targetEntity == null)
                    return Remember(memory, idem, 404, new { error = "Цель не найдена" });
                var ownTarget = parsedTarget == player.ShipEntityId
                    || targetEntity.ControllerPlayerId == player.PlayerId;
                if (!ownTarget && await discoveryRepo.GetAsync(player.PlayerId, parsedTarget, ct) == null)
                    return Remember(memory, idem, 403, new { error = "Цель не открыта игроком" });
                goalX = targetEntity.X;
                goalY = targetEntity.Y;
                targetEntityId = parsedTarget;
            }
            else
            {
                if (!codec.TryDecode(req.Glyph, out goalX, out goalY))
                    return Remember(memory, idem, 400, new { error = "Глиф не читается" });
                // Совместимость: если глиф соответствует единственной открытой орбитальной планете — включаем сопровождение.
                var discovered = await discoveryRepo.GetForPlayerAsync(player.PlayerId, ct);
                var matching = discovered.Where(record =>
                    string.Equals(record.TargetGlyph?.Trim(), req.Glyph?.Trim(), StringComparison.Ordinal)).ToList();
                if (matching.Count == 1)
                {
                    var cand = await world.GetEntityWithSlotsAsync(matching[0].EntityId, ct);
                    if (cand != null && OrbitStateJson.TryRead(cand.State, out var candOrbit) && candOrbit != null)
                    {
                        targetEntityId = cand.Id;
                        goalX = cand.X;
                        goalY = cand.Y;
                    }
                }
            }

            if (goalX == statusRow.X && goalY == statusRow.Y)
                return Remember(memory, idem, 400, new { error = "Цель совпадает с текущей позицией" });

            var courseStats = await shipStats.GetShipStatsAsync(shipId, ct);
            var speed = Math.Max(1L, courseStats.MaxSpeed);
            await navRepo.SetCourseAsync(shipId, goalX, goalY, speed, targetEntityId);
            tracker?.Add(shipId, ActiveFlags.InTransit);

            var turn = await turnRepo.GetCurrentTurnAsync();
            var (antMode, _) = await antennaRepo.GetAsync(shipId);
            var antennaChanged = FuelPhysics.IsDuplexMode(antMode);
            if (antennaChanged)
                await antennaRepo.SetAsync(shipId, "receive", turn + 1);

            var fromGlyph = codec.EncodeStable(statusRow.X, statusRow.Y);
            var toGlyph = codec.EncodeStable(goalX, goalY);
            await eventsRepo.AppendAsync(
                player.PlayerId,
                turn,
                "course",
                $"Курс по глифу: из {fromGlyph} → в {toGlyph} (скорость {speed} ед/ч)");
            _ = notifications.NotifyAsync(
                $"🚀 Корабль отправлен в путь: курс по глифу {toGlyph}, скорость {speed} ед/ч (игрок {player.DisplayName}).");
            var stream = RealtimeStreams.Entity(shipId);
            realtime.Enqueue(stream, turn, RealtimeEventTypes.NavUpdated,
                RealtimePayloadBuilder.BuildNavUpdated(
                    shipId, codec, statusRow.X, statusRow.Y, goalX, goalY,
                    "target", null, null, speed, courseStats.MaxSpeed));
            if (antennaChanged)
            {
                realtime.Enqueue(stream, turn, RealtimeEventTypes.AntennaUpdated,
                    RealtimePayloadBuilder.BuildAntennaUpdated(
                        shipId, "receive", turn + 1, turn));
            }

            return Remember(memory, idem, 200, new
            {
                message = "Курс проложен",
                glyph = toGlyph,
                speed,
                targetEntityId = targetEntityId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        });

        app.MapPost("/api/glyphs/heading", async (
            HttpContext http,
            HeadingCourseRequest req,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            TurnStateRepository turnRepo,
            PlayerEventRepository eventsRepo,
            GlyphCodec codec,
            GlyphIdempotencyMemory memory,
            ShipStatsProvider shipStats,
            EntityCommandGate gate,
            WorldRepository world,
            PropertyFileStore properties,
            MechanicRegistry mechanics,
            INotificationService notifications,
            IRealtimeBuffer realtime,
            ActiveEntityTracker? tracker,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(idem))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

            if (memory.TryGet(idem, out var status, out var body))
                return Results.Text(body, "application/json", statusCode: status);

            if (req.HeadingDeg < 0 || req.HeadingDeg > 359)
                return Remember(memory, idem, 400, new { error = "Угол должен быть от 0 до 359 градусов" });

            if (req.Hours < 1 || req.Hours > 720)
                return Remember(memory, idem, 400, new { error = "Длительность полёта: от 1 до 720 часов" });

            var target = await ResolveControllableAsync(
                req.EntityId, player, world, properties, mechanics, ct);
            if (target.Error != null)
                return Remember(memory, idem, target.Status, target.Error);
            var shipId = target.Entity!.Id;

            using var lease = await gate.AcquireAsync(shipId, ct);
            var statusRow = await navRepo.GetFullStatusAsync(shipId);
            if (statusRow == null)
                return Remember(memory, idem, 404, new { error = "Корабль не найден" });

            if (statusRow.Mode != "idle")
                return Remember(memory, idem, 409, new { error = "Корабль уже в пути, смена курса невозможна" });

            var headingStats = await shipStats.GetShipStatsAsync(shipId, ct);
            var speed = Math.Max(1L, headingStats.MaxSpeed);
            await navRepo.SetHeadingCourseAsync(shipId, req.HeadingDeg, req.Hours, speed);
            tracker?.Add(shipId, ActiveFlags.InTransit);

            var turn = await turnRepo.GetCurrentTurnAsync();
            var (antMode, _) = await antennaRepo.GetAsync(shipId);
            var antennaChanged = FuelPhysics.IsDuplexMode(antMode);
            if (antennaChanged)
                await antennaRepo.SetAsync(shipId, "receive", turn + 1);

            var fromGlyph = codec.EncodeStable(statusRow.X, statusRow.Y);
            await eventsRepo.AppendAsync(
                player.PlayerId,
                turn,
                "course",
                $"Курс по азимуту {req.HeadingDeg}° на {req.Hours} ч из {fromGlyph} (скорость {speed} ед/ч)");
            _ = notifications.NotifyAsync(
                $"🚀 Корабль отправлен в путь: азимут {req.HeadingDeg}° на {req.Hours} ч, скорость {speed} ед/ч (игрок {player.DisplayName}).");
            var stream = RealtimeStreams.Entity(shipId);
            realtime.Enqueue(stream, turn, RealtimeEventTypes.NavUpdated,
                RealtimePayloadBuilder.BuildNavUpdated(
                    shipId, codec, statusRow.X, statusRow.Y, null, null,
                    "heading", req.HeadingDeg, req.Hours, speed, headingStats.MaxSpeed));
            if (antennaChanged)
            {
                realtime.Enqueue(stream, turn, RealtimeEventTypes.AntennaUpdated,
                    RealtimePayloadBuilder.BuildAntennaUpdated(
                        shipId, "receive", turn + 1, turn));
            }

            return Remember(memory, idem, 200, new
            {
                message = $"Курс по азимуту {req.HeadingDeg}° на {req.Hours} ч принят",
                headingDeg = req.HeadingDeg,
                hours = req.Hours,
                speed,
            });
        });

        return app;
    }

    private static async Task<(WorldEntityRecord? Entity, int Status, object? Error)> ResolveControllableAsync(
        string? rawEntityId,
        AuthenticatedPlayer player,
        WorldRepository world,
        PropertyFileStore properties,
        MechanicRegistry mechanics,
        CancellationToken ct)
    {
        var entityId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(rawEntityId)
            && !OwnedEntityRules.TryParseEntityId(rawEntityId, out entityId))
            return (null, 400, new { error = "entityId: нужен EntityId строкой." });

        var entity = await world.GetEntityWithSlotsAsync(entityId, ct);
        if (entity == null)
            return (null, 404, new { error = "Сущность не найдена." });
        if (entityId != player.ShipEntityId && entity.ControllerPlayerId != player.PlayerId)
            return (null, 403, new { error = "Нет доступа к сущности." });
        if (!OwnedEntityRules.HasSpeedProperty(entity, properties, mechanics))
            return (null, 400, new { error = "У сущности нет свойства speed." });

        return (entity, 200, null);
    }

    private static IResult Remember(GlyphIdempotencyMemory memory, string key, int status, object payload)
    {
        var body = JsonSerializer.Serialize(payload, Json);
        memory.Remember(key, status, body);
        return Results.Text(body, "application/json", statusCode: status);
    }
}
