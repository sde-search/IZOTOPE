using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Эндпоинты навигации: GET /api/navigation/status, POST /api/navigation/course.
/// Все требуют Bearer-авторизации.
/// </summary>
public static class NavigationEndpoint
{
    public static IServiceCollection AddNavigation(this IServiceCollection services)
    {
        return services;
    }

    public static IEndpointRouteBuilder MapNavigationEndpoints(this IEndpointRouteBuilder app)
    {
        // GET /api/navigation/status
        app.MapGet("/api/navigation/status", async (
            HttpContext http,
            NavigationRepository navRepo,
            TurnStateRepository turnRepo,
            ShipStatsProvider shipStats,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not Models.AuthenticatedPlayer player)
                return Results.Unauthorized();

            var status = await navRepo.GetStatusAsync(player.ShipEntityId);
            if (status == null)
                return Results.NotFound(new { error = "Ship not found" });

            var (x, y, targetX, targetY, speed) = status.Value;
            var currentTurn = await turnRepo.GetCurrentTurnAsync();
            var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);

            var inTransit = targetX.HasValue;
            long remainingDist = 0;
            long estimatedTicks = 0;
            var sp = stats.MaxSpeed;

            if (inTransit)
            {
                var dx = targetX!.Value - x;
                var dy = targetY!.Value - y;
                var dxAbs = dx < 0 ? (ulong)(-dx) : (ulong)dx;
                var dyAbs = dy < 0 ? (ulong)(-dy) : (ulong)dy;
                var distSq = new UInt128(0, dxAbs) * new UInt128(0, dxAbs)
                           + new UInt128(0, dyAbs) * new UInt128(0, dyAbs);
                var distance = IntegerMath.Sqrt(distSq);
                remainingDist = (long)(distance & UInt64.MaxValue);
                estimatedTicks = sp > 0 ? (remainingDist + sp - 1) / sp : 0;
            }

            return Results.Ok(new NavigationStatusResponse
            {
                ShipEntityId = new EntityId((ulong)player.ShipEntityId),
                CurrentX = x,
                CurrentY = y,
                IsInTransit = inTransit,
                TargetX = targetX,
                TargetY = targetY,
                Speed = sp,
                MaxSpeed = stats.MaxSpeed,
                RemainingDistance = new QuantumMass(new UInt128(0, (ulong)remainingDist)),
                EstimatedTicks = estimatedTicks,
                CurrentTurn = currentTurn,
            });
        });

        // POST /api/navigation/course
        app.MapPost("/api/navigation/course", async (
            HttpContext http,
            CourseRequest req,
            NavigationRepository navRepo,
            TurnStateRepository turnRepo,
            PlayerEventRepository eventsRepo,
            ShipStatsProvider shipStats,
            INotificationService notifications,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not Models.AuthenticatedPlayer player)
                return Results.Unauthorized();

            var status = await navRepo.GetStatusAsync(player.ShipEntityId);
            if (status == null)
                return Results.NotFound(new { error = "Ship not found" });

            var (x, y, targetX, targetY, _) = status.Value;

            // Нельзя задать курс, если уже в пути
            if (targetX.HasValue)
                return Results.Conflict(new { error = "Корабль уже в пути, смена курса невозможна" });

            // Нельзя лететь на то же место
            if (req.TargetX == x && req.TargetY == y)
                return Results.BadRequest(new { error = "Цель совпадает с текущей позицией" });

            var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
            var defaultSpeed = stats.MaxSpeed;
            await navRepo.SetCourseAsync(player.ShipEntityId, req.TargetX, req.TargetY, defaultSpeed);
            var turn = await turnRepo.GetCurrentTurnAsync();
            await eventsRepo.AppendAsync(
                player.PlayerId,
                turn,
                "course",
                $"Курс по координатам: ({x}, {y}) → ({req.TargetX}, {req.TargetY}), скорость {defaultSpeed} ед/ч");
            _ = notifications.NotifyAsync(
                $"🚀 Корабль отправлен в путь: курс к координатам ({req.TargetX}, {req.TargetY}), скорость {defaultSpeed} ед/ч (игрок {player.DisplayName}).");

            return Results.Ok(new { message = "Курс проложен", targetX = req.TargetX, targetY = req.TargetY, speed = defaultSpeed });
        });

        return app;
    }
}