using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Регистрирует эндпоинт GET /api/world/overview и его зависимости в DI.
/// При наличии connectionString к PostgreSQL и TigerBeetle — использует
/// PgWorldOverviewProvider с полной сверкой баланса; без них — заглушку.
/// </summary>
public static class WorldOverviewEndpoint
{
    /// <summary>
    /// Добавляет провайдер WorldOverview в DI.
    /// </summary>
    public static IServiceCollection AddWorldOverview(
        this IServiceCollection services,
        string? pgConnectionString = null,
        string? tbAddress = null,
        uint substanceLedgerId = 1)
    {
        if (!string.IsNullOrWhiteSpace(pgConnectionString))
        {
            services.AddSingleton(new SchemaInitializer(pgConnectionString));
            services.AddSingleton(new WorldRepository(pgConnectionString));
            services.AddSingleton(new PlayerRepository(pgConnectionString));

            TigerBeetleLedgerService? ledger = null;
            if (!string.IsNullOrWhiteSpace(tbAddress))
            {
                ledger = new TigerBeetleLedgerService(tbAddress);
                services.AddSingleton(ledger);
            }

            services.AddSingleton<IWorldOverviewProvider>(sp =>
                new PgWorldOverviewProvider(
                    sp.GetRequiredService<WorldRepository>(),
                    sp.GetRequiredService<PlayerRepository>(),
                    ledger,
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