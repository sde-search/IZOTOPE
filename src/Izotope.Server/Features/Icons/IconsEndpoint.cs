using System.Collections.Concurrent;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Icons;

/// <summary>
/// Эндпоинты иконок:
/// - GET /api/icon/{entityId}        — иконка сущности (отрицательный = вещество)
/// - GET /api/icons/substance/{id}   — иконка вещества по LedgerId
/// - GET /api/player/portrait        — портрет текущего игрока
/// - GET /api/player/{id}/portrait   — портрет игрока по ID
/// </summary>
public static class IconsEndpoint
{
    /// <summary>Кеш иконок веществ (58 шт). Вычисляются один раз при старте.</summary>
    private static readonly ConcurrentDictionary<uint, byte[]> SubstancePngCache = new();
    private static readonly ConcurrentDictionary<long, byte[]> EntityPngCache = new();
    private static readonly ConcurrentDictionary<long, byte[]> PortraitPngCache = new();
    private static readonly byte[] FallbackPng;

    static IconsEndpoint()
    {
        // Пустая иконка 32×32 (чёрный квадрат) — фолбэк при ошибке
        var empty = new IconRgba();
        empty.Fill(5, 5, 6);
        FallbackPng = PngEncoder.Encode(empty);
    }

    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapIconsEndpoints(this IEndpointRouteBuilder app)
    {
        // GET /api/icon/{id} — универсальный эндпоинт
        app.MapGet("/api/icon/{id:long}", async (long id, HttpContext http, CancellationToken ct) =>
        {
            byte[]? png = null;

            if (id < 0)
            {
                // Отрицательный ID = вещество: /api/icon/-201 → Bullder
                var ledgerId = new LedgerId((uint)(-id));
                png = GetSubstancePng(ledgerId);
            }
            else
            {
                png = await GetEntityPngAsync(id, http.RequestServices.GetService<WorldRepository>(), ct);
            }

            if (png == null) png = FallbackPng;

            return Results.File(png, "image/png",
                lastModified: DateTimeOffset.UnixEpoch,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{HashPng(png)}\"", isWeak: false));
        });

        // GET /api/icons/substance/{ledgerId}
        app.MapGet("/api/icons/substance/{ledgerId:int}", (int ledgerId) =>
        {
            var id = new LedgerId((uint)ledgerId);
            var png = GetSubstancePng(id);
            return Results.File(png, "image/png",
                lastModified: DateTimeOffset.UnixEpoch,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{HashPng(png)}\"", isWeak: false));
        });

        // GET /api/player/portrait — портрет текущего игрока (или детерминированный для id=1 без сессии).
        app.MapGet("/api/player/portrait", (HttpContext http) =>
        {
            var playerId = http.Items["Player"] is AuthenticatedPlayer player ? player.PlayerId : 1L;
            return PortraitFile(playerId);
        });

        // GET /api/player/{id}/portrait — детерминированный портрет игрока по ID.
        app.MapGet("/api/player/{id:long}/portrait", (long id) => PortraitFile(id));

        return app;
    }

    private static IResult PortraitFile(long playerId)
    {
        var png = PortraitPngCache.GetOrAdd(playerId, PortraitRenderer.RenderPng);
        return Results.File(png, "image/png",
            lastModified: DateTimeOffset.UnixEpoch,
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{HashPng(png)}\"", isWeak: false));
    }

    private static async Task<byte[]?> GetEntityPngAsync(long id, WorldRepository? world, CancellationToken ct)
    {
        if (EntityPngCache.TryGetValue(id, out var cached))
            return cached;

        if (world == null)
            return null;

        var template = await world.GetTemplateNameAsync(id, ct);
        if (template == null)
            return null;

        var kind = EntityTemplates.GetMapKind(template);
        if (kind == EntityTemplates.MapKindOther)
            return null;

        var png = PngEncoder.Encode(EntityIconRecipe.Render(kind, id));
        EntityPngCache[id] = png;
        return png;
    }

    private static byte[] GetSubstancePng(LedgerId ledgerId)
    {
        return SubstancePngCache.GetOrAdd(ledgerId.Value, id =>
        {
            if (id < 1 || id > 322)
                return FallbackPng;

            var icon = SubstanceIcon.Render(new LedgerId(id));
            return PngEncoder.Encode(icon);
        });
    }

    private static string HashPng(byte[] png)
    {
        // Простой хеш для ETag (чтобы не SHA-256 на каждый запрос)
        uint h = 2166136261;
        foreach (var b in png)
            h = (h ^ b) * 16777619;
        return h.ToString("x8");
    }
}