using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Izotope.Server.Services;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Fuel;

/// <summary>
/// Состояние топливного бака и шлака корабля из TigerBeetle: GET /api/ship/fuel.
/// </summary>
public static class FuelEndpoint
{
    public static IEndpointRouteBuilder MapFuelEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ship/fuel", async (
            HttpContext http,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            IServiceProvider services,
            ShipStatsProvider shipStats,
            ShipFuelProfile fuelProfile,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var ledger = services.GetService<TigerBeetleLedgerService>();
            var shipEid = new EntityId((ulong)player.ShipEntityId);

            UInt128 protium = UInt128.Zero;
            UInt128 slag = UInt128.Zero;
            if (ledger != null)
            {
                var protAcc = AccountId.From(shipEid, SubstanceLedgers.Protium);
                var slagAcc = AccountId.From(shipEid, SubstanceLedgers.Slag);
                var posted = await ledger.GetPostedBatchAsync([protAcc, slagAcc]);
                if (posted.TryGetValue(protAcc, out var p)) protium = p.Balance;
                if (posted.TryGetValue(slagAcc, out var s)) slag = s.Balance;
            }

            var status = await navRepo.GetFullStatusAsync(player.ShipEntityId, ct);
            var inTransit = status != null && status.Mode != "idle";
            var (antennaMode, _) = await antennaRepo.GetAsync(player.ShipEntityId, ct);
            var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
            var tankCap = stats.TankCapacity;
            var profile = await fuelProfile.GetAsync(player.ShipEntityId, ct);
            var settings = profile.Settings;

            var burnPerHour = inTransit
                ? FuelMath.ComputeFlightBurn(
                    settings,
                    antennaMode,
                    profile.Modifiers,
                    profile.Mass,
                    profile.TotalMass,
                    profile.CargoMass).FuelToBurn
                : UInt128.Zero;
            var harvestPerHour = inTransit
                ? UInt128.Zero
                : FuelMath.ComputeIdleHarvest(settings, protium, tankCap, antennaMode);

            return Results.Ok(new
            {
                protium = protium.ToString(),
                tankCapacity = tankCap.ToString(),
                slag = slag.ToString(),
                inTransit,
                antennaMode,
                burnPerHour = burnPerHour.ToString(),
                harvestPerHour = harvestPerHour.ToString(),
                burnSubstance = settings.BurnSubstance,
                wasteSubstance = settings.WasteSubstance,
                harvestSubstance = settings.HarvestSubstance,
                harvestRadius = settings.HarvestRadius,
                massMode = settings.MassMode,
                mass = profile.Mass.ToString(),
                totalMass = profile.TotalMass.ToString(),
                cargoMass = profile.CargoMass.ToString(),
                modifiers = profile.Modifiers.Count,
            });
        });

        return app;
    }
}
