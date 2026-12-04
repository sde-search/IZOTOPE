using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Events;

/// <summary>
/// Постоянный журнал событий игрока: GET /api/events.
/// </summary>
public static class EventsEndpoint
{
    public static IEndpointRouteBuilder MapEventsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/events", async (HttpContext http, PlayerEventRepository repo, CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var limitStr = http.Request.Query["limit"].FirstOrDefault();
            var limit = int.TryParse(limitStr, out var parsed) ? parsed : 500;
            var rows = await repo.GetForPlayerAsync(player.PlayerId, limit, ct);

            return Results.Ok(rows.Select(e => new
            {
                id = e.Id,
                turn = e.Turn,
                kind = e.Kind,
                message = e.Message,
                createdAt = e.CreatedAt.ToString("O"),
            }));
        });

        return app;
    }
}
