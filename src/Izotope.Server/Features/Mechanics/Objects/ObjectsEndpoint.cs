using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Mechanics.Objects;

/// <summary>Список своих объектов для панели карты и страницы ИИ: GET /api/mechanics/objects.</summary>
public static class ObjectsEndpoint
{
    public static IEndpointRouteBuilder MapObjectsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/objects", async (
            HttpContext http,
            WorldRepository? world,
            PropertyFileStore? properties,
            GlyphCodec codec,
            CancellationToken ct) =>
        {
            if (!TryGetPlayer(http, out var player))
                return Results.Unauthorized();
            if (!HasRequiredServices(world, properties))
                return ServicesUnavailable();

            var entities = await world!.GetOwnedEntitiesAsync(
                player.PlayerId, player.ShipEntityId, ct);
            var objects = Describe(
                entities, player.PlayerId, player.ShipEntityId, properties!.Catalog(), codec);
            return Results.Ok(new { objects });
        });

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
        PropertyFileStore? properties) =>
        world != null && properties != null;

    public static IResult ServicesUnavailable() =>
        Results.Json(new { error = "PostgreSQL не подключён" }, statusCode: 503);

    public static IReadOnlyList<OwnedObjectDto> Describe(
        IEnumerable<WorldEntityRecord> entities,
        long playerId,
        long shipId,
        IReadOnlyDictionary<string, GameProperty> catalog,
        GlyphCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        var result = new List<OwnedObjectDto>();
        foreach (var entity in entities)
        {
            if (entity.Id != shipId && entity.ControllerPlayerId != playerId)
                continue;
            var mechanics = MechanicsOf(entity, catalog);
            result.Add(new OwnedObjectDto
            {
                Id = entity.Id.ToString(CultureInfo.InvariantCulture),
                Name = string.IsNullOrWhiteSpace(entity.DisplayName)
                    ? entity.TemplateName
                    : entity.DisplayName,
                DisplayName = entity.DisplayName,
                TemplateName = entity.TemplateName,
                BlueprintId = entity.BlueprintId,
                Glyph = codec.EncodeStable(entity.X, entity.Y),
                IsShip = entity.Id == shipId,
                HasAi = mechanics.Contains("ai", StringComparer.Ordinal),
                HasMining = mechanics.Any(key =>
                    key.StartsWith("mining.", StringComparison.Ordinal)),
                HasCargo = mechanics.Contains("cargo", StringComparer.Ordinal),
                Mechanics = mechanics,
            });
        }

        return result;
    }

    public static IReadOnlyList<string> MechanicsOf(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in entity.Properties)
        {
            if (!catalog.TryGetValue(id, out var property))
                continue;
            var key = PropertyRules.NormalizeKey(property.Reader);
            if (key.Length > 0 && seen.Add(key))
                keys.Add(key);
        }

        return keys;
    }
}
