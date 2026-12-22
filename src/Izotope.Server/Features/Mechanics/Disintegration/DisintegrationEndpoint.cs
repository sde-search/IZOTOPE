using System.Globalization;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Disintegration;

/// <summary>API расщепления: GET status, POST start и POST stop.</summary>
public static class DisintegrationEndpoint
{
    public static IEndpointRouteBuilder MapDisintegrationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/disintegration/status", HandleStatusAsync);
        app.MapPost("/api/mechanics/disintegration/start", HandleStartAsync);
        app.MapPost("/api/mechanics/disintegration/stop", HandleStopAsync);
        return app;
    }

    public static async Task<IResult> HandleStatusAsync(
        HttpContext http,
        string? entityId,
        DisintegrationService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        var requestedId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(entityId)
            && !OwnedEntityRules.TryParseEntityId(entityId, out requestedId))
            return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });
        return ToResult(await service.GetStatusAsync(player, requestedId, ct));
    }

    public static async Task<IResult> HandleStartAsync(
        HttpContext http,
        DisintegrationStartRequest request,
        DisintegrationService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"].FirstOrDefault()))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        var requestedId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(request.EntityId)
            && !OwnedEntityRules.TryParseEntityId(request.EntityId, out requestedId))
            return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });

        UInt128? amount = null;
        if (!string.IsNullOrWhiteSpace(request.Amount))
        {
            if (!UInt128.TryParse(
                    request.Amount.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var parsedAmount)
                || parsedAmount == UInt128.Zero)
                return Results.BadRequest(new { error = "amount: нужен положительный UInt128 строкой." });
            amount = parsedAmount;
        }

        long? sourceId = null;
        if (!string.IsNullOrWhiteSpace(request.SourceEntityId))
        {
            if (!OwnedEntityRules.TryParseEntityId(request.SourceEntityId, out var parsedSource))
                return Results.BadRequest(new { error = "sourceEntityId: нужен EntityId строкой." });
            sourceId = parsedSource;
        }

        return ToResult(await service.StartAsync(player, requestedId, amount, sourceId, ct));
    }

    public static async Task<IResult> HandleStopAsync(
        HttpContext http,
        DisintegrationStopRequest request,
        DisintegrationService? service,
        CancellationToken ct = default)
    {
        if (http.Items["Player"] is not AuthenticatedPlayer player)
            return Results.Unauthorized();
        if (service == null)
            return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
        if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"].FirstOrDefault()))
            return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });

        var requestedId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(request.EntityId)
            && !OwnedEntityRules.TryParseEntityId(request.EntityId, out requestedId))
            return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });

        return ToResult(await service.StopAsync(player, requestedId, ct));
    }

    private static IResult ToResult(DisintegrationService.Outcome outcome) =>
        outcome.StatusCode == 200
            ? Results.Ok(outcome.Status)
            : Results.Json(
                new { error = outcome.Error, code = outcome.Code },
                statusCode: outcome.StatusCode);
}
