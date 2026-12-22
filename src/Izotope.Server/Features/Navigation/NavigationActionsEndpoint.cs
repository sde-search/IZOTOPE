using System.Globalization;
using System.Text;
using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Navigation;

/// <summary>POST /api/navigation/land|takeoff|point: посадка, взлёт и точечный курс без x/y.</summary>
public static class NavigationActionsEndpoint
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapNavigationActionsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/navigation/land", async (HttpContext http, CancellationToken ct) =>
        {
            var request = await ReadBodyAsync<NavigationStopRequest>(http, ct);
            if (request.Error != null) return request.Error;
            return await HandleLandAsync(
                http, request.Value, http.RequestServices.GetService<WorldRepository>(),
                http.RequestServices.GetService<PlanetLandingService>(), ct);
        });
        app.MapPost("/api/navigation/takeoff", async (HttpContext http, CancellationToken ct) =>
        {
            var request = await ReadBodyAsync<NavigationStopRequest>(http, ct);
            if (request.Error != null) return request.Error;
            return await HandleTakeoffAsync(
                http, request.Value, http.RequestServices.GetService<WorldRepository>(),
                http.RequestServices.GetService<PlanetLandingService>(), ct);
        });
        app.MapPost("/api/navigation/point", async (HttpContext http, CancellationToken ct) =>
        {
            var request = await ReadBodyAsync<NavigationPointRequest>(http, ct);
            if (request.Error != null) return request.Error;
            return await HandlePointAsync(
                http, request.Value,
                http.RequestServices.GetService<NavigationRepository>(),
                http.RequestServices.GetService<WorldRepository>(),
                http.RequestServices.GetService<PropertyFileStore?>(),
                http.RequestServices.GetService<MechanicRegistry>(),
                http.RequestServices.GetService<ShipStatsProvider>(),
                http.RequestServices.GetService<PlayerEventRepository>(),
                http.RequestServices.GetService<NavigationIdempotencyMemory>(),
                http.RequestServices.GetService<GlyphCodec>(),
                http.RequestServices.GetService<EntityCommandGate>(),
                http.RequestServices.GetService<ActiveEntityTracker>(),
                http.RequestServices.GetService<TurnStateRepository>(),
                http.RequestServices.GetService<IRealtimeBuffer>(),
                ct);
        });
        return app;
    }

    public static async Task<IResult> HandleLandAsync(
        HttpContext http,
        NavigationStopRequest? request,
        WorldRepository? world,
        PlanetLandingService? landingService,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (world == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (landingService == null)
            return Results.Json(new { error = "Сервис посадки недоступен" }, statusCode: 503);

        var (entity, accessError) = await OwnedEntityRules.ResolveAsync(request?.EntityId, player, world, ct);
        if (accessError != null)
            return accessError;
        var result = await landingService.LandAsync(entity!.Id, player.PlayerId, idem.Trim(), ct);
        return OutcomeResult(result);
    }

    public static async Task<IResult> HandleTakeoffAsync(
        HttpContext http,
        NavigationStopRequest? request,
        WorldRepository? world,
        PlanetLandingService? landingService,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (world == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (landingService == null)
            return Results.Json(new { error = "Сервис посадки недоступен" }, statusCode: 503);

        var (entity, accessError) = await OwnedEntityRules.ResolveAsync(request?.EntityId, player, world, ct);
        if (accessError != null)
            return accessError;
        var result = await landingService.TakeoffAsync(entity!.Id, player.PlayerId, idem.Trim(), ct);
        return OutcomeResult(result);
    }

    public static async Task<IResult> HandlePointAsync(
        HttpContext http,
        NavigationPointRequest? request,
        NavigationRepository? navRepo,
        WorldRepository? world,
        PropertyFileStore? properties,
        MechanicRegistry? mechanics,
        ShipStatsProvider? shipStats,
        PlayerEventRepository? events,
        NavigationIdempotencyMemory? memory,
        GlyphCodec? codec,
        EntityCommandGate? gate,
        ActiveEntityTracker? tracker,
        TurnStateRepository? turns,
        IRealtimeBuffer? realtime,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (navRepo == null || world == null || codec == null || shipStats == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (memory != null && memory.TryGet(idem.Trim(), out var cachedStatus, out var cachedBody))
            return Results.Text(cachedBody, "application/json", statusCode: cachedStatus);
        if (request == null)
            return Remember(memory, idem.Trim(), 400, new
            {
                error = "Тело: entityId?, bearingMillideg 0..359999, distance 1..10000000",
            });
        if (!PointCourseMath.TryOffsetFromPolar(
                request.BearingMillideg, request.Distance, out var dx, out var dy))
        {
            return Remember(memory, idem.Trim(), 400, new
            {
                error = "Некорректный полярный вектор точки: bearingMillideg 0..359999, distance 1..10000000.",
            });
        }

        var entityId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(request.EntityId)
            && !OwnedEntityRules.TryParseEntityId(request.EntityId, out entityId))
            return Remember(memory, idem.Trim(), 400, new { error = "entityId: нужен EntityId строкой." });
        var entity = await world.GetEntityWithSlotsAsync(entityId, ct);
        if (entity == null)
            return Remember(memory, idem.Trim(), 404, new { error = "Сущность не найдена." });
        if (entityId != player.ShipEntityId && entity.ControllerPlayerId != player.PlayerId)
            return Remember(memory, idem.Trim(), 403, new { error = "Нет доступа к сущности." });
        if (properties != null && mechanics != null
            && !OwnedEntityRules.HasSpeedProperty(entity, properties, mechanics))
            return Remember(memory, idem.Trim(), 400, new { error = "У сущности нет свойства speed." });

        using var lease = gate != null ? await gate.AcquireAsync(entityId, ct) : null;
        var statusRow = await navRepo.GetFullStatusAsync(entityId, ct);
        if (statusRow == null)
            return Remember(memory, idem.Trim(), 404, new { error = "Корабль не найден" });
        if (!string.Equals(statusRow.Mode, "idle", StringComparison.Ordinal))
        {
            return Remember(memory, idem.Trim(), 409, new
            {
                error = "Корабль уже в пути, смена курса невозможна",
                code = "in_transit",
            });
        }
        if (!PointCourseMath.TryAddCoords(
                statusRow.X, statusRow.Y, dx, dy, out var targetX, out var targetY))
            return Remember(memory, idem.Trim(), 400, new { error = "Целевая точка вне допустимого диапазона координат." });

        var stats = await shipStats.GetShipStatsAsync(entityId, ct);
        var speed = Math.Max(1L, stats.MaxSpeed);
        await navRepo.SetCourseAsync(entityId, targetX, targetY, speed, null);
        tracker?.Add(entityId, ActiveFlags.InTransit);

        var turn = turns != null ? await turns.GetCurrentTurnAsync(ct) : 0;
        var targetGlyph = codec.EncodeStable(targetX, targetY);
        if (events != null)
        {
            await events.AppendAsync(
                player.PlayerId, turn, "course",
                $"Курс в точку {targetGlyph}: азимут {(request.BearingMillideg / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)}° "
                + $"на {request.Distance} ед. (скорость {speed} ед/ч).", ct);
        }
        if (realtime != null)
        {
            realtime.Enqueue(
                RealtimeStreams.Entity(entityId), turn, RealtimeEventTypes.NavUpdated,
                RealtimePayloadBuilder.BuildNavUpdated(
                    entityId, codec, statusRow.X, statusRow.Y, targetX, targetY,
                    "target", null, null, speed, stats.MaxSpeed));
        }

        return Remember(memory, idem.Trim(), 200, new
        {
            entityId = entityId.ToString(CultureInfo.InvariantCulture),
            mode = "target",
            targetGlyph,
            bearingDeg = request.BearingMillideg / 1000.0,
            distance = request.Distance,
            speed,
        });
    }

    private static IResult OutcomeResult(PlanetLandingService.PlanetActionOutcome result)
    {
        if (result.StatusCode != 200)
        {
            return result.Code != null
                ? Results.Json(new { error = result.Error, code = result.Code }, statusCode: result.StatusCode)
                : Results.Json(new { error = result.Error }, statusCode: result.StatusCode);
        }
        return Results.Ok(new
        {
            entityId = result.EntityId.ToString(CultureInfo.InvariantCulture),
            planetStatus = result.PlanetStatus,
            planetId = result.PlanetId?.ToString(CultureInfo.InvariantCulture),
            planetName = result.PlanetName,
        });
    }

    private static IResult Remember(NavigationIdempotencyMemory? memory, string key, int status, object payload)
    {
        var body = JsonSerializer.Serialize(payload, Json);
        memory?.Remember(key, status, body);
        return Results.Text(body, "application/json", statusCode: status);
    }

    private static async Task<(T? Value, IResult? Error)> ReadBodyAsync<T>(HttpContext http, CancellationToken ct)
        where T : class
    {
        if (http.Request.ContentLength is null or 0)
            return (null, null);
        try
        {
            using var reader = new StreamReader(
                http.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var text = await reader.ReadToEndAsync(ct);
            if (string.IsNullOrWhiteSpace(text))
                return (null, null);
            var value = JsonSerializer.Deserialize<T>(text, Json);
            return (value, null);
        }
        catch (JsonException)
        {
            return (null, Results.BadRequest(new { error = "Тело запроса: ожидается корректный JSON." }));
        }
    }
}
