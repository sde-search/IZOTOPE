using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>План и статус стройки: JSON без UI-зависимостей (Unity/CLI).</summary>
public static class ConstructionEndpoints
{
    public static IEndpointRouteBuilder MapConstructionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/construction/plan", async (
            HttpContext http,
            string? entityId,
            string? blueprintId,
            WorldRepository world,
            PropertyFileStore properties,
            BlueprintCatalogProvider blueprintCatalog,
            IWorldView worldView,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(blueprintId))
                return Results.BadRequest(new { error = "blueprintId обязателен." });

            var resolved = await ResolveBuilder(entityId, player, world, properties, ct);
            if (resolved.Error != null)
                return resolved.Error;
            var builderId = resolved.BuilderId;
            var property = resolved.Property;

            var blueprints = await blueprintCatalog.LoadAsync(ct);
            var blueprint = blueprints.GetBlueprint(blueprintId);
            if (blueprint == null)
                return Results.NotFound(new { error = $"Чертёж «{blueprintId}» не найден." });

            var settings = ConstructionSettings.From(property.Parameters, Izotope.Core.Mechanics.Randomizer.Default, (ulong)builderId);
            var state = ConstructionStateJson.Parse(
                MechanicContextBuilder.ReadState(resolved.Entity.State, ConstructionMechanic.KeyName));
            var payer = builderId == player.ShipEntityId ? builderId : player.ShipEntityId;
            var balances = await worldView.GetBalancesAsync(payer, ct);
            var payerEntity = payer == builderId
                ? resolved.Entity
                : await world.GetEntityWithSlotsAsync(payer, ct);
            var free = FreeBalances(balances, payerEntity);

            return Results.Ok(ConstructionPlanService.Build(
                builderId,
                blueprint,
                settings,
                ConstructionMath.ExpectedComponents(blueprint),
                free,
                state.Orders.Count));
        });

        app.MapGet("/api/mechanics/construction/status", async (
            HttpContext http,
            string? entityId,
            WorldRepository world,
            PropertyFileStore properties,
            BlueprintCatalogProvider blueprintCatalog,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var resolved = await ResolveBuilder(entityId, player, world, properties, ct);
            if (resolved.Error != null)
                return resolved.Error;
            var builderId = resolved.BuilderId;
            var entity = resolved.Entity;
            var property = resolved.Property;

            var settings = ConstructionSettings.From(property.Parameters, Izotope.Core.Mechanics.Randomizer.Default, (ulong)builderId);
            var state = ConstructionStateJson.Parse(
                MechanicContextBuilder.ReadState(entity.State, ConstructionMechanic.KeyName));
            var blueprints = await blueprintCatalog.LoadAsync(ct);
            var catalog = properties.Catalog();
            var built = MechanicContextBuilder.Build(
                entity,
                property,
                catalog,
                Izotope.Core.Mechanics.Randomizer.Default,
                (ulong)builderId);
            var speed = MechanicChannels.EfficiencyPermille(
                built.Cells,
                MechanicChannels.WithKey(built.Properties, "construction.speed"));
            var slow = MechanicChannels.EfficiencyPermille(
                built.Cells,
                MechanicChannels.WithKey(built.Properties, "construction.slow"));
            var step = ConstructionMath.ProgressStep(settings.Rate, speed, slow);

            return Results.Ok(ConstructionStatusService.Build(
                builderId,
                state,
                blueprints,
                checked((int)settings.Queue),
                settings.TickUnit,
                step));
        });

        return app;
    }

    private static async Task<BuilderResolution> ResolveBuilder(
        string? entityId,
        AuthenticatedPlayer player,
        WorldRepository world,
        PropertyFileStore properties,
        CancellationToken ct)
    {
        var builderId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(entityId))
        {
            if (!ulong.TryParse(entityId, out var requested) || requested == 0)
                return new BuilderResolution(Results.BadRequest(new { error = "entityId: нужен EntityId строкой." }));
            builderId = checked((long)requested);
        }

        var entity = await world.GetEntityWithSlotsAsync(builderId, ct);
        if (entity == null)
            return new BuilderResolution(Results.NotFound(new { error = "Строитель не найден." }));

        var catalog = properties.Catalog();
        var property = entity.Properties
            .Select(id => catalog.GetValueOrDefault(id))
            .FirstOrDefault(candidate => candidate != null
                && string.Equals(
                    PropertyRules.NormalizeKey(candidate.Reader),
                    ConstructionMechanic.KeyName,
                    StringComparison.Ordinal));
        if (property == null)
        {
            return new BuilderResolution(Results.BadRequest(
                new { error = "У строителя нет свойства механики 'construction'." }));
        }

        return new BuilderResolution(builderId, entity, property);
    }

    /// <summary>Свободные остатки плательщика: баланс минус установленные ячейки.</summary>
    private static IReadOnlyDictionary<LedgerId, UInt128> FreeBalances(
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        WorldEntityRecord? entity)
    {
        var installed = new Dictionary<LedgerId, UInt128>();
        if (entity != null)
        {
            foreach (var cell in MechanicContextBuilder.ReadMaterials(entity.SlotsJson))
                installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
        }

        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var (ledger, balance) in balances)
        {
            var free = CargoLedger.Free(balance, installed.GetValueOrDefault(ledger));
            if (free > UInt128.Zero)
                result[ledger] = free;
        }

        return result;
    }

    private sealed record BuilderResolution(
        long BuilderId,
        WorldEntityRecord Entity,
        GameProperty Property,
        IResult? Error = null)
    {
        public BuilderResolution(IResult error)
            : this(0, null!, null!, error)
        {
        }
    }
}
