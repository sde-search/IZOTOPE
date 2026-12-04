using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// [DEV-ONLY] Эндпоинт для ручной прокрутки тиков (+1ч / +24ч): POST /api/admin/tick?count=N.
/// Используется исключительно при разработке и тестировании.
/// В боевом режиме отключается флагом Simulation:AllowManualTick = false
/// (время идёт автоматически по часовому таймеру сервера).
/// </summary>
public static class TurnEndpoint
{
    public static IServiceCollection AddTurns(this IServiceCollection services, bool allowManualTick = true)
    {
        services.AddSingleton(new TurnOptions { AllowManualTick = allowManualTick });
        return services;
    }

    public static IEndpointRouteBuilder MapTurnEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/tick", async (
            HttpContext http,
            TurnOptions options,
            NavigationRepository navRepo,
            TurnStateRepository turnRepo) =>
        {
            if (!options.AllowManualTick)
                return Results.NotFound(new { error = "Ручной тик доступен только в dev-режиме" });

            if (http.Items["Player"] is not AuthenticatedPlayer)
                return Results.Unauthorized();

            // Парсим count из query
            var countStr = http.Request.Query["count"].FirstOrDefault() ?? "1";
            if (!int.TryParse(countStr, out var count) || count < 1 || count > 24)
                count = 1;

            long totalShipsMoved = 0;
            long totalShipsArrived = 0;

            for (var t = 0; t < count; t++)
            {
                // 1. Инкрементируем ход
                await turnRepo.IncrementTurnAsync();

                // 2. Получаем все активные курсы
                var activeCourses = await navRepo.GetActiveCoursesAsync();

                foreach (var (shipId, x, y, targetX, targetY, speed) in activeCourses)
                {
                    // 3. Вычисляем шаг
                    var step = NavigationMath.CalculateStep(x, y, targetX, targetY, speed);
                    totalShipsMoved++;

                    // 4. Обновляем позицию
                    await navRepo.UpdateShipPositionAsync(shipId, step.NewX, step.NewY, step.Arrived);

                    if (step.Arrived)
                        totalShipsArrived++;
                }
            }

            var newTurn = await turnRepo.GetCurrentTurnAsync();

            return Results.Ok(new TickResultDto
            {
                CurrentTurn = newTurn,
                TicksProcessed = count,
                ShipsMoved = totalShipsMoved,
                ShipsArrived = totalShipsArrived,
            });
        });

        return app;
    }
}