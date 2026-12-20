using Izotope.Core.Storage;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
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
            string? entityId,
            WorldRepository world,
            NavigationRepository navRepo,
            AntennaRepository antennaRepo,
            IServiceProvider services,
            ShipStatsProvider shipStats,
            ShipFuelProfile fuelProfile,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var shipId = player.ShipEntityId;
            WorldEntityRecord? shipRecord = null;
            if (!string.IsNullOrWhiteSpace(entityId))
            {
                if (!TryResolveEntityId(entityId, out var requestedId))
                    return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });
                shipRecord = await world.GetEntityWithSlotsAsync(requestedId, ct);
                var denied = CheckEntityAccess(requestedId, player, shipRecord);
                if (denied != null)
                    return denied;
                shipId = requestedId;
            }

            var ledger = services.GetService<ILedgerService>();
            var shipEid = new EntityId((ulong)shipId);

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

            var status = await navRepo.GetFullStatusAsync(shipId, ct);
            var inTransit = status != null && status.Mode != "idle";
            var (antennaMode, _) = await antennaRepo.GetAsync(shipId, ct);
            var stats = await shipStats.GetShipStatsAsync(shipId, ct);
            var tankCap = stats.TankCapacity;
            shipRecord ??= await world.GetEntityWithSlotsAsync(shipId, ct);
            var installedProtium = InstalledProtium(shipRecord);
            // Issue #19: protium = fill из свободного остатка; установленный 101 не виден в ответе и не входит в бак.
            var freeProtium = CargoLedger.Free(protium, installedProtium);
            var fill = FuelTankFill.Resolve(shipRecord?.State, freeProtium, tankCap);
            var cargoProtium = FuelTankFill.CargoProtium(freeProtium, fill);
            var profile = await fuelProfile.GetAsync(shipId, ct);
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
                : FuelMath.ComputeIdleHarvest(settings, fill, tankCap, antennaMode);

            return Results.Ok(new
            {
                protium = fill.ToString(),
                tankCapacity = tankCap.ToString(),
                cargoProtium = cargoProtium.ToString(),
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

    private static UInt128 InstalledProtium(WorldEntityRecord? entity)
    {
        var node = BlueprintSerializer.Deserialize(entity?.SlotsJson);
        if (node == null)
            return UInt128.Zero;
        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        return materials.GetValueOrDefault(SubstanceLedgers.Protium);
    }

    public static bool TryResolveEntityId(string? raw, out long entityId)
    {
        entityId = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        if (!ulong.TryParse(raw.Trim(), out var requested)
            || requested == 0
            || requested > (ulong)long.MaxValue)
            return false;

        entityId = (long)requested;
        return true;
    }

    public static IResult? CheckEntityAccess(
        long entityId,
        AuthenticatedPlayer player,
        WorldEntityRecord? entity)
    {
        if (entity == null)
            return Results.NotFound(new { error = "Сущность не найдена." });

        if (entityId != player.ShipEntityId
            && entity.ControllerPlayerId != player.PlayerId)
        {
            return Results.Json(
                new { error = "Нет доступа к сущности." },
                statusCode: 403);
        }

        return null;
    }
}
