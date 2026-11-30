using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Регистрирует эндпоинт GET /api/world/overview и его зависимости в DI.
/// </summary>
public static class WorldOverviewEndpoint
{
    /// <summary>
    /// Добавляет провайдер WorldOverview в DI.
    /// </summary>
    public static IServiceCollection AddWorldOverview(this IServiceCollection services)
    {
        services.AddSingleton<IWorldOverviewProvider, EmptyWorldOverviewProvider>();
        return services;
    }

    /// <summary>
    /// Маппит GET /api/world/overview и GET /api/world/overview/{format}.
    /// </summary>
    public static IEndpointRouteBuilder MapWorldOverview(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/world/overview", async (IWorldOverviewProvider provider) =>
        {
            var overview = await provider.GetOverviewAsync();
            return Results.Ok(overview);
        });

        return app;
    }
}