using System.Text.Json;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Служебный эндпоинт технической карты галактики: GET /api/world/map
/// (админ-ключ или Bearer игрока).
/// Отдаёт все звёзды, планеты и корабль в компактном массиве [id, kind, name, x, y, blueprintId, glyph].
/// </summary>
public static class WorldMapEndpoint
{
    public static IEndpointRouteBuilder MapWorldMap(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/world/map", HandleAsync);
        return app;
    }

    /// <summary>Обработчик GET /api/world/map: админ-авторизация, затем точки с глифами.</summary>
    public static async Task<IResult> HandleAsync(HttpContext http, IServiceProvider services)
    {
        var denied = MapAccessGuard.Authorize(http);
        if (denied != null)
            return denied;

        var repo = services.GetService<WorldRepository>();
        if (repo == null)
            return Results.Ok(new { points = Array.Empty<object>() });

        var codec = services.GetRequiredService<GlyphCodec>();
        var points = await repo.GetAllMapPointsAsync(http.RequestAborted);

        long minX = 0, maxX = 0, minY = 0, maxY = 0;
        var hasBounds = false;
        foreach (var p in points)
        {
            if (!hasBounds)
            {
                minX = maxX = p.X;
                minY = maxY = p.Y;
                hasBounds = true;
            }
            else
            {
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
        }

        http.Response.ContentType = "application/json; charset=utf-8";
        await using var writer = new Utf8JsonWriter(http.Response.BodyWriter);
        writer.WriteStartObject();
        writer.WriteNumber("defaultSpeed", 42);
        writer.WriteStartObject("bounds");
        writer.WriteNumber("minX", minX);
        writer.WriteNumber("maxX", maxX);
        writer.WriteNumber("minY", minY);
        writer.WriteNumber("maxY", maxY);
        writer.WriteEndObject();

        writer.WriteStartArray("points");
        foreach (var p in points)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(p.Id);
            writer.WriteNumberValue(p.Kind);
            writer.WriteStringValue(p.Name);
            writer.WriteNumberValue(p.X);
            writer.WriteNumberValue(p.Y);
            writer.WriteStringValue(p.BlueprintId ?? "");
            writer.WriteStringValue(codec.EncodeStable(p.X, p.Y));
            writer.WriteEndArray();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
        await writer.FlushAsync(http.RequestAborted);

        return Results.Empty;
    }
}
