using System.Globalization;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Cargo;

/// <summary>Публичные контейнеры: POST /api/containers/jettison и /api/containers/transfer.</summary>
public static class ContainerEndpoint
{
    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapContainerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/containers/jettison", HandleJettisonAsync);
        app.MapPost("/api/containers/transfer", HandleTransferAsync);
        return app;
    }

    public static async Task<IResult> HandleJettisonAsync(
        HttpContext http,
        ContainerJettisonRequest request,
        ModuleContainerService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        var shipId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(request.ShipEntityId)
            && !OwnedEntityRules.TryParseEntityId(request.ShipEntityId, out shipId))
            return Results.BadRequest(new { error = "shipEntityId: нужен EntityId строкой." });
        if (!OwnedEntityRules.TryParseEntityId(request.ContainerEntityId, out var containerId))
            return Results.BadRequest(new { error = "containerEntityId: нужен EntityId строкой." });

        var items = (request.Items ?? [])
            .Select(item => new ModuleContainerService.JettisonItem(item.LedgerId, item.Amount))
            .ToList();
        var result = await service.JettisonAsync(player, shipId, containerId, items, idem.Trim(), ct);
        if (result.StatusCode != 200)
            return ToError(result.StatusCode, result.Error, result.Code, result.Distance, result.MaxDistance,
                result.Need, result.Free, result.Available);

        return Results.Ok(new
        {
            shipEntityId = result.ShipId.ToString(CultureInfo.InvariantCulture),
            containerEntityId = result.ContainerId.ToString(CultureInfo.InvariantCulture),
            containerName = result.ContainerName,
            glyph = result.Glyph,
            transferredItems = (result.Transferred ?? []).Select(line => new
            {
                ledgerId = line.LedgerId,
                name = line.Name,
                amount = line.Amount.ToString(CultureInfo.InvariantCulture),
            }),
            containerUsed = result.ContainerUsed.ToString(CultureInfo.InvariantCulture),
            containerCapacity = result.ContainerCapacity.ToString(CultureInfo.InvariantCulture),
            shipUsed = result.ShipUsed.ToString(CultureInfo.InvariantCulture),
            shipOverCapacity = result.ShipOverCapacity,
        });
    }

    public static async Task<IResult> HandleTransferAsync(
        HttpContext http,
        ContainerTransferRequest request,
        ModuleContainerService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        var idem = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idem))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        var observerId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(request.ObserverEntityId)
            && !OwnedEntityRules.TryParseEntityId(request.ObserverEntityId, out observerId))
            return Results.BadRequest(new { error = "observerEntityId: нужен EntityId строкой." });
        if (!OwnedEntityRules.TryParseEntityId(request.ContainerEntityId, out var containerId))
            return Results.BadRequest(new { error = "containerEntityId: нужен EntityId строкой." });

        var result = await service.TransferPublicAsync(
            player, observerId, containerId, request.Action,
            request.LedgerId, request.Amount, idem.Trim(), ct);
        if (result.StatusCode != 200)
            return ToError(result.StatusCode, result.Error, result.Code, result.Distance, result.MaxDistance,
                result.Need, result.Free, result.Available);

        return Results.Ok(new
        {
            shipEntityId = result.ShipId.ToString(CultureInfo.InvariantCulture),
            containerEntityId = result.ContainerId.ToString(CultureInfo.InvariantCulture),
            action = result.Action,
            ledgerId = result.LedgerId,
            amount = result.Amount.ToString(CultureInfo.InvariantCulture),
            containerUsed = result.ContainerUsed.ToString(CultureInfo.InvariantCulture),
            containerCapacity = result.ContainerCapacity.ToString(CultureInfo.InvariantCulture),
            shipUsed = result.ShipUsed.ToString(CultureInfo.InvariantCulture),
            shipCapacity = result.ShipCapacity.ToString(CultureInfo.InvariantCulture),
            shipOverCapacity = result.ShipOverCapacity,
        });
    }

    private static IResult ToError(
        int statusCode,
        string? error,
        string? code,
        string? distance,
        string? maxDistance,
        string? need,
        string? free,
        string? available)
    {
        if (string.Equals(code, "too_far", StringComparison.Ordinal))
        {
            return Results.Json(new { error, code, distance, maxDistance }, statusCode: statusCode);
        }
        if (code is "container_capacity_exceeded" or "ship_cargo_full")
        {
            return Results.Json(new { error, code, need, free }, statusCode: statusCode);
        }
        if (code is "insufficient_cargo" or "insufficient_container")
        {
            return Results.Json(new { error, code, need, available }, statusCode: statusCode);
        }
        return Results.Json(new { error, code }, statusCode: statusCode);
    }
}
