using Izotope.Core.Storage;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Cargo;

/// <summary>
/// Трюм корабля из TigerBeetle и вместимость корпуса: GET /api/ship/cargo.
/// </summary>
public static class CargoEndpoint
{
    public static IEndpointRouteBuilder MapCargoEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ship/cargo", async (
            HttpContext http,
            string? entityId,
            WorldRepository world,
            ShipStatsProvider shipStats,
            PropertyFileStore properties,
            IServiceProvider services,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var shipId = player.ShipEntityId;
            WorldEntityRecord? record = null;
            if (!string.IsNullOrWhiteSpace(entityId))
            {
                if (!TryResolveEntityId(entityId, out var requestedId))
                    return Results.BadRequest(new { error = "entityId: нужен EntityId строкой." });
                record = await world.GetEntityWithSlotsAsync(requestedId, ct);
                var denied = CheckEntityAccess(requestedId, player, record);
                if (denied != null)
                    return denied;
                shipId = requestedId;
            }

            record ??= await world.GetEntityWithSlotsAsync(shipId, ct);
            var node = BlueprintSerializer.Deserialize(record?.SlotsJson);
            var installed = node == null
                ? new Dictionary<LedgerId, UInt128>()
                : BlueprintValidator.FlattenTotalMaterials(node);
            var hullCapacity = node == null
                ? UInt128.Zero
                : CargoHoldMath.Capacity(node, MaterialTraitRegistry.Default);
            var catalog = properties.Catalog();
            var attached = record == null
                ? []
                : record.Properties
                    .Select(id => catalog.GetValueOrDefault(id))
                    .Where(property => property != null)
                    .Select(property => property!)
                    .ToList();
            var resolved = CargoCapacity.Resolve(
                attached, hullCapacity, Izotope.Core.Mechanics.Randomizer.Default,
                (ulong)shipId);
            var capacity = resolved.Capacity;

            var balances = new Dictionary<LedgerId, UInt128>();
            var ledger = services.GetService<ILedgerService>();
            if (ledger != null)
            {
                var ship = new EntityId((ulong)shipId);
                var accounts = SubstanceLedgers.AllSubstances
                    .Select(id => AccountId.From(ship, id))
                    .ToList();
                var posted = await ledger.GetBalancesAsync(accounts);
                foreach (var id in SubstanceLedgers.AllSubstances)
                {
                    if (posted.TryGetValue(AccountId.From(ship, id), out var mass) && mass.Value > UInt128.Zero)
                        balances[id] = mass.Value;
                }
            }

            var stats = await shipStats.GetShipStatsAsync(shipId, ct);
            // Issue #19: бак резервируется из freeProtium; установленная ячейка 101 остаётся в составе, но не в трюме и не в баке.
            var fuel = FuelTankFill.Reserve(
                record?.State, balances, installed, stats.TankCapacity);
            var stacks = CargoBook.Stacks(balances, installed, fuel);
            var used = CargoBook.Used(stacks);

            return Results.Ok(new
            {
                capacity = capacity.ToString(),
                capacitySource = resolved.Source,
                used = used.ToString(),
                overCapacity = used > capacity,
                lines = stacks.Select(stack => new
                {
                    ledgerId = stack.Ledger.Value,
                    name = SubstanceNames.GetName(stack.Ledger),
                    amount = stack.Amount.ToString(),
                }),
            });
        });

        return app;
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
