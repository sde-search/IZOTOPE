using System.Globalization;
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

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>API производства: список чертежей, план и статус станка.</summary>
public static class CraftEndpoints
{
    public static IEndpointRouteBuilder MapCraftEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/mechanics/craft/blueprints", async (
            HttpContext http,
            BlueprintCatalogProvider blueprintCatalog,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer)
                return Results.Unauthorized();

            var infos = await blueprintCatalog.LoadInfosAsync(ct);
            var blueprints = infos
                .Where(blueprint => blueprint.Cells.Count > 0 || blueprint.Nodes.Count > 0)
                .Select(blueprint => new
                {
                    blueprintId = blueprint.Id,
                    name = blueprint.Name,
                    category = blueprint.Category,
                })
                .ToList();
            return Results.Ok(new { blueprints });
        });

        app.MapGet("/api/mechanics/craft/plan", async (
            HttpContext http,
            string? entityId,
            string? blueprintId,
            string? key,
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

            var resolved = await ResolveStationAsync(entityId, player, world, properties, ct, key);
            if (resolved.Error != null)
                return resolved.Error;

            var entity = resolved.Entity;
            var property = resolved.Property;
            var resolvedKey = resolved.Key;
            var tier = resolved.Tier;
            var stationId = resolved.StationId;

            var blueprints = await blueprintCatalog.LoadAsync(ct);
            var blueprint = blueprints.GetBlueprint(blueprintId);
            if (blueprint == null)
                return Results.NotFound(new { error = $"Чертёж «{blueprintId}» не найден." });

            var settings = CraftSettings.From(
                tier, property.Parameters, Randomizer.Default, (ulong)stationId);
            var state = CraftStateJson.Parse(
                MechanicContextBuilder.ReadState(entity.State, resolvedKey));
            IReadOnlyList<BlueprintCellRef> snapshotCells;
            if (blueprint.Nodes.Count > 0)
            {
                snapshotCells = CraftMath.RollCells(
                    blueprint.Nodes,
                    blueprint.Id,
                    (ulong)stationId,
                    (long)state.NextOrderNumber);
            }
            else
            {
                snapshotCells = blueprint.Cells.ToList();
            }

            var components = BlueprintRecipeMath.RequiredComponents(snapshotCells);
            var spendErrors = BlueprintRecipeMath.ValidateSpendable(components.Keys);

            var balances = await worldView.GetBalancesAsync(entity.Id, ct);
            var cells = MechanicContextBuilder.ReadMaterials(entity.SlotsJson);
            var free = CraftCargo.FreeCargo(balances, cells);

            var ordered = components.OrderBy(pair => pair.Key.Value).ToList();
            var required = ordered.Select(pair =>
            {
                var available = free.GetValueOrDefault(pair.Key);
                return new
                {
                    ledgerId = pair.Key.Value,
                    name = SubstanceNames.GetName(pair.Key),
                    need = pair.Value.ToString(CultureInfo.InvariantCulture),
                    available = available.ToString(CultureInfo.InvariantCulture),
                    enough = available >= pair.Value,
                };
            }).ToList();

            var reasons = new List<string>();
            foreach (var pair in ordered)
            {
                var available = free.GetValueOrDefault(pair.Key);
                if (available < pair.Value)
                {
                    reasons.Add(
                        $"Не хватает вещества {SubstanceNames.GetName(pair.Key)}: "
                        + $"нужно {pair.Value}, есть {available}.");
                }
            }

            if (components.Count == 0)
                reasons.Add("Чертёж пуст.");
            reasons.AddRange(spendErrors);
            if (!CraftCargo.HasProperty(resolved.Attached, CargoCapacity.Key))
                reasons.Add("У станка нет свойства cargo.");
            if (state.Order != null)
                reasons.Add("Станок уже занят производством.");

            var built = MechanicContextBuilder.Build(
                entity, property, resolved.Catalog, Randomizer.Default, (ulong)stationId);
            var share = (int)CraftMath.SpeedSubstanceSharePermille(
                settings.SpeedSubstance, built.Cells, property);
            var effectiveRate = CraftMath.EffectiveRatePerHour(settings, built.Channel, share);
            var step = CraftMath.ProgressStep(settings, built.Channel, share);
            var total = BlueprintRecipeMath.TotalMass(components);
            var estimatedTicks = CraftMath.EstimatedTicks(total, step);

            var hullPlan = UInt128.Zero;
            foreach (var cell in cells)
                hullPlan += cell.Mass;
            var tankPlan = TankCapacity.Resolve(
                resolved.Attached, hullPlan, Randomizer.Default, (ulong)stationId).Capacity;
            // Issue #19: план/статус крафта видят топливо из fill (включая установленную ячейку 101).
            var fuelAvailable = CraftCargo.FuelAvailable(
                entity.TemplateName,
                balances,
                cells,
                settings.FuelSubstance,
                entity.State,
                tankPlan);
            var fuelEnough = CraftMath.CanBurnFuel(fuelAvailable, settings.FuelPerHour);

            return Results.Ok(new
            {
                mechanicKey = resolvedKey,
                blueprintId = blueprint.Id,
                blueprintName = blueprint.Name,
                category = blueprint.Category,
                required,
                totalMass = total.ToString(CultureInfo.InvariantCulture),
                busy = state.Order != null,
                activeOrder = state.Order != null,
                rate = settings.RatePerHour,
                effectiveRate,
                estimatedTicks,
                canCraft = reasons.Count == 0,
                reasons,
                fuel = new
                {
                    substance = settings.FuelSubstance,
                    name = SubstanceNames.GetName(new LedgerId(settings.FuelSubstance)),
                    available = fuelAvailable.ToString(CultureInfo.InvariantCulture),
                    perHour = settings.FuelPerHour,
                    enough = fuelEnough,
                },
            });
        });

        app.MapGet("/api/mechanics/craft/status", async (
            HttpContext http,
            string? entityId,
            string? key,
            WorldRepository world,
            PropertyFileStore properties,
            IWorldView worldView,
            CancellationToken ct) =>
        {
            if (http.Items["Player"] is not AuthenticatedPlayer player)
                return Results.Unauthorized();

            var resolved = await ResolveStationAsync(entityId, player, world, properties, ct, key);
            if (resolved.Error != null)
                return resolved.Error;

            var entity = resolved.Entity;
            var property = resolved.Property;
            var resolvedKey = resolved.Key;
            var tier = resolved.Tier;
            var stationId = resolved.StationId;

            var state = CraftStateJson.Parse(
                MechanicContextBuilder.ReadState(entity.State, resolvedKey));
            var order = state.Order;
            if (order == null)
                return Results.Ok(new { mechanicKey = resolvedKey, order = (object?)null });

            var settings = CraftSettings.From(
                tier, property.Parameters, Randomizer.Default, (ulong)stationId);
            var balances = await worldView.GetBalancesAsync(entity.Id, ct);
            var cells = MechanicContextBuilder.ReadMaterials(entity.SlotsJson);
            var built = MechanicContextBuilder.Build(
                entity, property, resolved.Catalog, Randomizer.Default, (ulong)stationId);
            var share = (int)CraftMath.SpeedSubstanceSharePermille(
                settings.SpeedSubstance, built.Cells, property);
            var step = CraftMath.ProgressStep(settings, built.Channel, share);
            var effectiveRate = CraftMath.EffectiveRatePerHour(settings, built.Channel, share);
            var hullStatus = UInt128.Zero;
            foreach (var cell in cells)
                hullStatus += cell.Mass;
            var tankStatus = TankCapacity.Resolve(
                resolved.Attached, hullStatus, Randomizer.Default, (ulong)stationId).Capacity;
            var fuelAvailable = CraftCargo.FuelAvailable(
                entity.TemplateName,
                balances,
                cells,
                settings.FuelSubstance,
                entity.State,
                tankStatus);
            var fuelEnough = CraftMath.CanBurnFuel(fuelAvailable, settings.FuelPerHour);

            var total = CraftStateJson.MassOf(order.TotalMass);
            var progress = CraftStateJson.MassOf(order.Progress);
            var remaining = CraftMath.RemainingMass(total, progress);
            var remainingHours = CraftMath.EstimatedTicks(remaining, step);
            var blocked = !fuelEnough;
            var blockReason = blocked
                ? $"Нет топлива: нужно {settings.FuelPerHour}, есть {fuelAvailable}."
                : null;

            return Results.Ok(new
            {
                mechanicKey = resolvedKey,
                order = new
                {
                    blueprintId = order.BlueprintId,
                    name = order.BlueprintName,
                    category = order.Category,
                    progress = order.Progress,
                    totalMass = order.TotalMass,
                    remainingMass = remaining.ToString(CultureInfo.InvariantCulture),
                    remainingHours,
                    blocked,
                    blockReason,
                    fuelPerHour = settings.FuelPerHour,
                    fuelAvailable = fuelAvailable.ToString(CultureInfo.InvariantCulture),
                    rate = settings.RatePerHour,
                    effectiveRate,
                },
            });
        });

        return app;
    }

    private static async Task<StationResolution> ResolveStationAsync(
        string? entityId,
        AuthenticatedPlayer player,
        WorldRepository world,
        PropertyFileStore properties,
        CancellationToken ct,
        string? requestedKey = null)
    {
        var stationId = player.ShipEntityId;
        if (!string.IsNullOrWhiteSpace(entityId))
        {
            if (!ulong.TryParse(entityId, out var requested)
                || requested == 0
                || requested > (ulong)long.MaxValue)
            {
                return new StationResolution(
                    Results.BadRequest(new { error = "entityId: нужен EntityId строкой." }));
            }

            stationId = (long)requested;
        }

        var entity = await world.GetEntityWithSlotsAsync(stationId, ct);
        if (entity == null)
            return new StationResolution(Results.NotFound(new { error = "Станок не найден." }));
        if (stationId != player.ShipEntityId && entity.ControllerPlayerId != player.PlayerId)
        {
            return new StationResolution(
                Results.Json(new { error = "Нет доступа к сущности." }, statusCode: 403));
        }

        var catalog = properties.Catalog();
        var attached = entity.Properties
            .Select(id => catalog.GetValueOrDefault(id))
            .Where(candidate => candidate != null)
            .Select(candidate => candidate!)
            .ToList();

        if (!string.IsNullOrWhiteSpace(requestedKey))
        {
            var normalizedRequested = PropertyRules.NormalizeKey(requestedKey);
            foreach (var candidate in attached)
            {
                if (!TryTierOf(candidate.Reader, out var tier, out var key))
                    continue;
                if (!string.Equals(key, normalizedRequested, StringComparison.Ordinal))
                    continue;
                return new StationResolution(
                    stationId, entity, candidate, tier, key, catalog, attached);
            }

            return new StationResolution(
                Results.BadRequest(new { error = $"У станка нет свойства механики {requestedKey}." }));
        }

        foreach (var candidate in attached)
        {
            if (!TryTierOf(candidate.Reader, out var tier, out var key))
                continue;
            return new StationResolution(
                stationId, entity, candidate, tier, key, catalog, attached);
        }

        return new StationResolution(
            Results.BadRequest(new { error = "У станка нет свойства механики craft." }));
    }

    private static bool TryTierOf(string? reader, out int tier, out string key)
    {
        var normalized = PropertyRules.NormalizeKey(reader);
        for (var candidate = 1; candidate <= 3; candidate++)
        {
            var candidateKey = CraftSettings.KeyForTier(candidate);
            if (!string.Equals(normalized, candidateKey, StringComparison.Ordinal))
                continue;
            tier = candidate;
            key = candidateKey;
            return true;
        }

        tier = 0;
        key = "";
        return false;
    }

    private sealed record StationResolution(
        long StationId,
        WorldEntityRecord Entity,
        GameProperty Property,
        int Tier,
        string Key,
        IReadOnlyDictionary<string, GameProperty> Catalog,
        IReadOnlyList<GameProperty> Attached,
        IResult? Error = null)
    {
        public StationResolution(IResult error)
            : this(0, null!, null!, 0, "", null!, [], error)
        {
        }
    }
}
