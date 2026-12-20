using Izotope.Server.DI;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Realtime;

/// <summary>Эндпоинты Real-Time, доступные только на игровом сервере (EndpointHost.Game).</summary>
public static class RealtimeEndpoints
{
    [EndpointMap(EndpointHost.Game)]
    public static IEndpointRouteBuilder MapRealtimeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/realtime-ticket", (HttpContext http, RealtimeTicketStore tickets) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();
            return Results.Ok(new RealtimeTicketResponse
            {
                Ticket = tickets.CreateTicket(player),
                ExpiresInSeconds = RealtimeTicketStore.TtlSeconds,
                HubUrl = "/hubs/game",
            });
        });

        return app;
    }
}
