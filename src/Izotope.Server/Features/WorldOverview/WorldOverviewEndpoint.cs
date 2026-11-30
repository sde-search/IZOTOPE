using Izotope.Infrastructure.Postgres;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Регистрирует эндпоинт GET /api/world/overview и его зависимости в DI.
/// При наличии строки подключения к PostgreSQL использует PgWorldOverviewProvider,
/// иначе — временную заглушку EmptyWorldOverviewProvider.
/// </summary>
public static class WorldOverviewEndpoint
{
    /// <summary>
    /// Добавляет провайдер WorldOverview в DI.
    /// Если connectionString передан и непустой — регистрирует PgWorldOverviewProvider,
    /// иначе — временную заглушку.
    /// </summary>
    public static IServiceCollection AddWorldOverview(this IServiceCollection services, string? connectionString = null)
    {
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton(new SchemaInitializer(connectionString));
            services.AddSingleton(new WorldRepository(connectionString));
            services.AddSingleton<IWorldOverviewProvider, PgWorldOverviewProvider>();
        }
        else
        {
            services.AddSingleton<IWorldOverviewProvider, EmptyWorldOverviewProvider>();
        }

        return services;
    }

    /// <summary>
    /// Маппит GET /api/world/overview.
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