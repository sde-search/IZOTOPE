using Izotope.Core.Mechanics;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Эндпоинты ходов:
/// - GET /api/turns/clock — статус серверного таймера и обратный отсчёт.
/// - [DEV-ONLY] POST /api/admin/tick?count=N — ручная прокрутка (+1ч / +24ч).
/// </summary>
public static class TurnEndpoint
{
    public static IServiceCollection AddTurns(
        this IServiceCollection services,
        TurnOptions? options = null)
    {
        services.AddSingleton(options ?? new TurnOptions());
        RegisterFuelAdapters(services);

        // Авторегистрация всех реализаций IServerTurnPhase в сборке сервера
        var phaseTypes = typeof(TurnEndpoint).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IServerTurnPhase).IsAssignableFrom(t));
        foreach (var pt in phaseTypes)
            services.AddSingleton(typeof(IServerTurnPhase), pt);

        services.AddSingleton<TurnProcessor>();
        services.AddHostedService<HourlyTurnService>();
        return services;
    }

    public static IEndpointRouteBuilder MapTurnEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/turns/clock", async (TurnProcessor processor, CancellationToken ct) =>
        {
            var status = await processor.GetClockStatusAsync(ct);
            return Results.Ok(status);
        });

        app.MapPost("/api/admin/tick", async (
            HttpContext http,
            TurnOptions options,
            TurnProcessor processor,
            CancellationToken ct) =>
        {
            if (!options.AllowManualTick)
                return Results.NotFound(new { error = "Ручной тик доступен только в dev-режиме" });

            if (http.Items["Player"] is not AuthenticatedPlayer)
                return Results.Unauthorized();

            var countStr = http.Request.Query["count"].FirstOrDefault() ?? "1";
            if (!int.TryParse(countStr, out var count) || count < 1 || count > 24)
                count = 1;
            long? dtSeconds = null;
            var dtStr = http.Request.Query["dtSeconds"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(dtStr))
            {
                if (!long.TryParse(dtStr, out var parsedDt) || parsedDt < 1 || parsedDt > 86_400)
                    return Results.BadRequest(new { error = "dtSeconds: целое от 1 до 86400." });
                dtSeconds = parsedDt;
            }

            var result = await processor.ProcessTicksAsync(
                count, "manual-dev", ct, dtSeconds ?? 3600, forceClockTick: true);
            return Results.Ok(result);
        });

        return app;
    }

    // Issue #9: IFlightFuelBurner / IIdleFuelHarvester из сборки, без имени FuelTurnHandler
    private static void RegisterFuelAdapters(IServiceCollection services)
    {
        var assembly = typeof(TurnEndpoint).Assembly;
        foreach (var type in assembly.GetTypes())
        {
            if (type is not { IsClass: true, IsAbstract: false })
                continue;
            var flight = typeof(IFlightFuelBurner).IsAssignableFrom(type);
            var idle = typeof(IIdleFuelHarvester).IsAssignableFrom(type);
            if (!flight && !idle)
                continue;

            services.AddSingleton(type);
            if (flight)
            {
                services.AddSingleton(
                    typeof(IFlightFuelBurner),
                    sp => (IFlightFuelBurner)sp.GetRequiredService(type));
            }

            if (idle)
            {
                services.AddSingleton(
                    typeof(IIdleFuelHarvester),
                    sp => (IIdleFuelHarvester)sp.GetRequiredService(type));
            }
        }
    }
}
