using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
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
            WorldRepository world,
            ShipStatsProvider shipStats,
            PropertyFileStore properties,
            IServiceProvider services,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var record = await world.GetEntityWithSlotsAsync(player.ShipEntityId, ct);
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
                (ulong)player.ShipEntityId);
            var capacity = resolved.Capacity;

            var balances = new Dictionary<LedgerId, UInt128>();
            var ledger = services.GetService<TigerBeetleLedgerService>();
            if (ledger != null)
            {
                var ship = new EntityId((ulong)player.ShipEntityId);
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

            var stats = await shipStats.GetShipStatsAsync(player.ShipEntityId, ct);
            var protium = balances.GetValueOrDefault(SubstanceLedgers.Protium);
            var fuel = protium < stats.TankCapacity ? protium : stats.TankCapacity;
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
}
