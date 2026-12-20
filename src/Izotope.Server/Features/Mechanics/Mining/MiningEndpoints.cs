using System.Diagnostics.CodeAnalysis;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>API статуса добычи: GET /api/mechanics/mining/status.</summary>
public static class MiningEndpoints
{
    public static IEndpointRouteBuilder MapMiningEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/mining/status", async (
            HttpContext http,
            string? entityId,
            WorldRepository? world,
            PropertyFileStore? properties,
            IWorldView? worldView,
            GlyphCodec codec,
            CancellationToken ct) =>
        {
            if (!TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (!HasRequiredServices(world, properties, worldView))
                return Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);
            if (!TryResolveEntityId(entityId, player.ShipEntityId, out var minerId))
                return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });

            var entity = await world!.GetEntityWithSlotsAsync(minerId, ct);
            var denied = CheckEntityAccess(minerId, player, entity);
            if (denied != null)
                return denied;

            var catalog = properties!.Catalog();
            var attached = entity!.Properties
                .Select(id => catalog.GetValueOrDefault(id))
                .Where(candidate => candidate != null)
                .Select(candidate => candidate!)
                .ToList();
            var service = new MiningStatusService(worldView!, codec);
            return Results.Ok(await service.BuildAsync(entity, attached, ct));
        });

        app.MapMiningSettingsEndpoints();

        return app;
    }

    public static bool TryGetPlayer(
        HttpContext http,
        [NotNullWhen(true)] out AuthenticatedPlayer? player)
    {
        if (http.Items["Player"] is AuthenticatedPlayer found)
        {
            player = found;
            return true;
        }

        player = null;
        return false;
    }

    public static bool HasRequiredServices(
        WorldRepository? world,
        PropertyFileStore? properties,
        IWorldView? worldView) =>
        world != null && properties != null && worldView != null;

    public static bool TryResolveEntityId(
        string? raw,
        long defaultEntityId,
        out long entityId)
    {
        entityId = defaultEntityId;
        if (string.IsNullOrWhiteSpace(raw))
            return true;

        if (!ulong.TryParse(raw.Trim(), out var requested)
            || requested == 0
            || requested > (ulong)long.MaxValue)
            return false;

        entityId = (long)requested;
        return true;
    }

    public static IResult? CheckEntityAccess(
        long entityId,
        AuthenticatedPlayer player,
        WorldEntityRecord? entity)
    {
        if (entity == null)
            return Results.NotFound(new { error = "Сущность не найдена." });

        if (entityId != player.ShipEntityId
            && entity.ControllerPlayerId != player.PlayerId)
        {
            return Results.Json(
                new { error = "Нет доступа к сущности." },
                statusCode: 403);
        }

        return null;
    }
}
