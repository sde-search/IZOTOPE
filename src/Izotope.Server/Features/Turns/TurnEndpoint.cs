using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Эндпоинт для ручного тика: POST /api/admin/tick?count=N.
/// Требует Bearer-авторизации.
/// </summary>
public static class TurnEndpoint
{
    public static IServiceCollection AddTurns(this IServiceCollection services)
    {
        return services;
    }

    public static IEndpointRouteBuilder MapTurnEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/tick", async (HttpContext http, NavigationRepository navRepo, TurnStateRepository turnRepo) =>
        {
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