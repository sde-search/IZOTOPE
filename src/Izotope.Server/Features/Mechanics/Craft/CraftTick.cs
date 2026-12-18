using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Часовой тик производства: топливо, прогресс и завершение заказа.</summary>
internal static class CraftTick
{
    public static async Task<IReadOnlyList<MechanicEffect>> AdvanceAsync(
        int tier,
        string key,
        MechanicRuntimeContext runtime,
        CancellationToken ct)
    {
        var state = CraftStateJson.Parse(runtime.StateJson);
        var order = state.Order;
        if (order == null)
            return [];

        if (!CraftMath.ShouldAccrue(order.LastTickTurn, runtime.Turn))
            return [];

        if (!CraftCargo.HasProperty(runtime.AllProperties, CargoCapacity.Key))
            return [];

        var activeProperty = runtime.AllProperties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            key,
            StringComparison.Ordinal));
        if (activeProperty == null)
            return [];

        var settings = CraftSettings.From(tier, runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        var stationId = checked((long)runtime.EntityId.Value);
        var station = await runtime.World.GetEntityAsync(stationId, ct);
        if (station == null)
            return [];

        var balances = await runtime.World.GetBalancesAsync(stationId, ct);
        var fuelAvailable = CraftCargo.FuelAvailable(
            station.TemplateName,
            runtime.AllProperties,
            balances,
            runtime.AllCells,
            settings.FuelSubstance,
            runtime.Randomizer,
            runtime.Seed);
        if (!CraftMath.CanBurnFuel(fuelAvailable, settings.FuelPerHour))
            return [];

        var share = (int)CraftMath.SpeedSubstanceSharePermille(
            settings.SpeedSubstance,
            runtime.AllCells,
            activeProperty);
        var step = CraftMath.ProgressStep(settings, runtime.Context.Channel, share);

        var effects = new List<MechanicEffect>();
        if (settings.FuelPerHour > 0)
        {
            effects.Add(new ConvertSubstanceEffect(
                runtime.EntityId,
                new LedgerId(settings.FuelSubstance),
                new LedgerId(settings.WasteSubstance),
                (UInt128)settings.FuelPerHour,
                DeterministicTransferId.BuildTurnOperationKey(
                    runtime.Turn,
                    400,
                    runtime.EntityId,
                    $"{key}:fuel")));
        }

        var progress = CraftStateJson.MassOf(order.Progress) + step;
        order.Progress = progress.ToString(CultureInfo.InvariantCulture);
        order.LastTickTurn = runtime.Turn;

        var total = CraftStateJson.MassOf(order.TotalMass);
        var remaining = CraftMath.RemainingMass(total, progress);
        if (remaining > UInt128.Zero)
        {
            effects.Add(new SetStateEffect(runtime.EntityId, key, CraftStateJson.Serialize(state)));
            return effects;
        }

        if (!TryParseSnapshot(order, out var components, out var cells))
            return [];

        var placement = await CraftPlacementResolver.ResolveAsync(runtime, station, order.Category, ct);
        effects.Add(new BuildEntityEffect(
            runtime.EntityId,
            order.BlueprintId,
            order.BlueprintName,
            order.Category,
            placement.X,
            placement.Y,
            placement.Parent,
            components,
            order.Properties,
            cells)
        {
            ComponentsFrom = SystemEntityIds.CraftEscrow,
        });

        state.Order = null;
        effects.Add(new SetStateEffect(runtime.EntityId, key, CraftStateJson.Serialize(state)));
        effects.Add(new EmitEventEffect(
            key,
            $"Производство «{order.BlueprintName}» завершено.",
            runtime.EntityId));
        return effects;
    }

    private static bool TryParseSnapshot(
        CraftOrder order,
        out Dictionary<uint, UInt128> components,
        out List<BlueprintCellRef> cells)
    {
        components = new Dictionary<uint, UInt128>();
        cells = [];

        foreach (var pair in order.Components)
        {
            if (!uint.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ledger)
                || !UInt128.TryParse(pair.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass))
                return false;
            if (mass > UInt128.Zero)
                components[ledger] = mass;
        }

        foreach (var cell in order.Cells)
        {
            if (!UInt128.TryParse(cell.Mass, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass))
                return false;
            if (mass > UInt128.Zero)
                cells.Add(new BlueprintCellRef(cell.Id, new LedgerId(cell.LedgerId), mass));
        }

        return components.Count > 0 && cells.Count > 0;
    }
}
