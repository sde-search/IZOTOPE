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
            string? entityId,
            NavigationRepository navRepo,
            TurnStateRepository turnRepo,
            ShipStatsProvider shipStats,
            WorldRepository world,
            PropertyFileStore properties,
            MechanicRegistry mechanics,
            GlyphCodec codec,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not Models.AuthenticatedPlayer player)
                return Results.Unauthorized();

            var (entity, accessError) = await OwnedEntityRules.ResolveAsync(entityId, player, world, ct);
            if (accessError != null)
                return accessError;
            var shipId = entity!.Id;
            if (!OwnedEntityRules.HasSpeedProperty(entity, properties, mechanics))
                return Results.BadRequest(new { error = "У сущности нет свойства speed." });

            var status = await navRepo.GetFullStatusAsync(shipId, ct);
            if (status == null)
                return Results.NotFound(new { error = "Ship not found" });

            var x = status.X;
            var y = status.Y;
            var mode = status.Mode;
            var targetX = mode == "target" ? status.TargetX : (long?)null;
            var targetY = mode == "target" ? status.TargetY : (long?)null;
            var currentTurn = await turnRepo.GetCurrentTurnAsync();
            var stats = await shipStats.GetShipStatsAsync(shipId, ct);

            var inTransit = mode != "idle";
            long remainingDist = 0;
            long estimatedTicks = 0;
            var sp = stats.MaxSpeed;

            if (inTransit)
            {
                if (mode == "target" && targetX.HasValue && targetY.HasValue)
                {
                    var dx = targetX.Value - x;
                    var dy = targetY.Value - y;
                    var dxAbs = dx < 0 ? (ulong)(-dx) : (ulong)dx;
                    var dyAbs = dy < 0 ? (ulong)(-dy) : (ulong)dy;
                    var distSq = new UInt128(0, dxAbs) * new UInt128(0, dxAbs)
                               + new UInt128(0, dyAbs) * new UInt128(0, dyAbs);
                    var distance = IntegerMath.Sqrt(distSq);
                    remainingDist = (long)(distance & UInt64.MaxValue);
                }
                else
                {
                    remainingDist = (long)(new UInt128(0, (ulong)Math.Max(0L, status.RemainingHours ?? 0)) * (ulong)Math.Max(0L, sp));
                }

                estimatedTicks = sp > 0 ? (remainingDist + sp - 1) / sp : 0;
            }

            var targetEntityId = status.TargetEntityId;
            string? targetName = null;
            if (targetEntityId.HasValue)
            {
                var names = await world.GetDisplayNamesByIdsAsync([targetEntityId.Value], ct);
                names.TryGetValue(targetEntityId.Value, out targetName);
            }
            var planetInfo = await new PlanetStatusService().ResolveAsync(world, entity!, ct);
            var isAdmin = AdminKeyGuard.IsAuthorized(http.Request);
            return Results.Ok(new NavigationStatusResponse
            {
                TargetEntityId = targetEntityId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                TargetName = string.IsNullOrWhiteSpace(targetName) ? null : targetName,
                PlanetStatus = planetInfo.Status,
                PlanetId = planetInfo.PlanetId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                PlanetName = string.IsNullOrWhiteSpace(planetInfo.PlanetName) ? null : planetInfo.PlanetName,
                ShipEntityId = new EntityId((ulong)shipId),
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
