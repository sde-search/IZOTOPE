using Izotope.Core.Constants;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Features.Auth;

/// <summary>
/// Регистрирует middleware аутентификации и эндпоинт GET /api/auth/me.
/// </summary>
public static class AuthEndpoint
{
    /// <summary>
    /// Добавляет AuthMiddleware в конвейер.
    /// </summary>
    public static IServiceCollection AddAuth(this IServiceCollection services)
    {
        return services;
    }

    /// <summary>
    /// Подключает AuthMiddleware в конвейере запросов.
    /// </summary>
    public static IApplicationBuilder UseAuthMiddleware(this IApplicationBuilder app)
    {
        return app.UseMiddleware<AuthMiddleware>();
    }

    /// <summary>
    /// Маппит эндпоинт GET /api/auth/me.
    /// </summary>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/me", async (HttpContext http) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(new PlayerMeResponse
            {
                PlayerId = new EntityId((ulong)player.PlayerId),
                DisplayName = player.DisplayName,
                ShipEntityId = new EntityId((ulong)player.ShipEntityId),
                KeyPrefix = player.KeyPrefix,
            });
        });

        return app;
    }
}