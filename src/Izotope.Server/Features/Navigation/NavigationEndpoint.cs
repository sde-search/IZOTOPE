using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Эндпоинт навигации: GET /api/navigation/status (Bearer).
/// Координаты отдаются стабильными глифами; сырые x/y — только админу (админ-карта).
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
            GlyphCodec codec,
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

            var isAdmin = AdminKeyGuard.IsAuthorized(http.Request);
            return Results.Ok(new NavigationStatusResponse
            {
                ShipEntityId = new EntityId((ulong)player.ShipEntityId),
                CurrentGlyph = codec.EncodeStable(x, y),
                CurrentX = isAdmin ? x : null,
                CurrentY = isAdmin ? y : null,
                IsInTransit = inTransit,
                TargetGlyph = targetX.HasValue && targetY.HasValue
                    ? codec.EncodeStable(targetX.Value, targetY.Value)
                    : null,
                TargetX = isAdmin ? targetX : null,
                TargetY = isAdmin ? targetY : null,
                Speed = sp,
                MaxSpeed = stats.MaxSpeed,
                RemainingDistance = new QuantumMass(new UInt128(0, (ulong)remainingDist)),
                EstimatedTicks = estimatedTicks,
                CurrentTurn = currentTurn,
            });
        });

        return app;
    }
}
