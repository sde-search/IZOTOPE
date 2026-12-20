using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Регистрирует эндпоинт GET /api/world/overview и его зависимости в DI.
/// При наличии connectionString к PostgreSQL — использует PgWorldOverviewProvider
/// с полной сверкой баланса через ILedgerService; без него — заглушку.
/// </summary>
public static class WorldOverviewEndpoint
{
    /// <summary>
    /// Добавляет провайдер WorldOverview в DI.
    /// </summary>
    public static IServiceCollection AddWorldOverview(
        this IServiceCollection services,
        string? pgConnectionString = null,
        uint substanceLedgerId = 1)
    {
        if (!string.IsNullOrWhiteSpace(pgConnectionString))
        {
            services.AddSingleton(new SchemaInitializer(pgConnectionString));
            services.AddSingleton(new WorldRepository(pgConnectionString));
            services.AddSingleton(new PlayerRepository(pgConnectionString));

            services.AddSingleton<IWorldOverviewProvider>(sp =>
                new PgWorldOverviewProvider(
                    sp.GetRequiredService<WorldRepository>(),
                    sp.GetRequiredService<GlyphCodec>(),
                    sp.GetRequiredService<PlayerRepository>(),
                    sp.GetService<ILedgerService>(),
                    substanceLedgerId));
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