using System.Globalization;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Modules;

/// <summary>Монтаж/демонтаж ShipModule: POST /api/modules/mount и /api/modules/unmount.</summary>
public static class ModuleMountEndpoint
{
    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapModuleMountEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/modules/mount", HandleMountAsync);
        app.MapPost("/api/modules/unmount", HandleUnmountAsync);
        return app;
    }

    public static async Task<IResult> HandleMountAsync(
        HttpContext http,
        ModuleMountRequest request,
        ModuleMountService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"].FirstOrDefault()))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (!OwnedEntityRules.TryParseEntityId(request.ShipEntityId, out var shipId))
            return Results.BadRequest(new { error = "shipEntityId: нужен EntityId строкой." });
        if (!OwnedEntityRules.TryParseEntityId(request.ModuleEntityId, out var moduleId))
            return Results.BadRequest(new { error = "moduleEntityId: нужен EntityId строкой." });

        var result = await service.MountAsync(player, shipId, moduleId, ct);
        if (result.StatusCode != 200)
            return ToError(result.StatusCode, result.Error, result.Code, result.Distance, result.MaxDistance);

        return Results.Ok(new
        {
            shipEntityId = result.ShipId.ToString(CultureInfo.InvariantCulture),
            shipName = result.ShipName,
            moduleEntityId = result.ModuleId.ToString(CultureInfo.InvariantCulture),
            moduleName = result.ModuleName,
            mountedCount = result.MountedCount,
            maxSlots = result.MaxSlots,
        });
    }

    public static async Task<IResult> HandleUnmountAsync(
        HttpContext http,
        ModuleUnmountRequest request,
        ModuleMountService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"].FirstOrDefault()))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (!OwnedEntityRules.TryParseEntityId(request.ModuleEntityId, out var moduleId))
            return Results.BadRequest(new { error = "moduleEntityId: нужен EntityId строкой." });

        var result = await service.UnmountAsync(player, moduleId, ct);
        if (result.StatusCode != 200)
            return ToError(result.StatusCode, result.Error, result.Code, null, null);

        return Results.Ok(new
        {
            shipEntityId = result.ShipId.ToString(CultureInfo.InvariantCulture),
            moduleEntityId = result.ModuleId.ToString(CultureInfo.InvariantCulture),
            moduleName = result.ModuleName,
            mounted = false,
        });
    }

    private static IResult ToError(
        int statusCode,
        string? error,
        string? code,
        string? distance,
        string? maxDistance)
    {
        if (string.Equals(code, "too_far_to_mount", StringComparison.Ordinal))
        {
            return Results.Json(new
            {
                error,
                code,
                distance,
                maxDistance,
            }, statusCode: statusCode);
        }

        return Results.Json(new { error, code }, statusCode: statusCode);
    }
}
