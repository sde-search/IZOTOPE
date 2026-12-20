using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;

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

        var stationId = checked((long)runtime.EntityId.Value);
        var station = await runtime.World.GetEntityAsync(stationId, ct);
        if (station == null)
            return Abort(key, runtime, state, order, null, "станок не найден");

        if (!CraftCargo.HasProperty(runtime.AllProperties, CargoCapacity.Key))
            return Abort(key, runtime, state, order, station, "нет свойства cargo");

        var activeProperty = runtime.AllProperties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            key,
            StringComparison.Ordinal));
        if (activeProperty == null)
            return Abort(key, runtime, state, order, station, "нет свойства механики");

        // Некорректные параметры (например, топливо и отход с разным составом прекурсоров)
        // не должны сжигать вещество в тике: Validate ловит это и на сохранении свойства.
        var parameterErrors = CraftSettings.Validate(tier, runtime.Context.Parameters);
        if (parameterErrors.Count > 0)
        {
            return
            [
                new EmitEventEffect(
                    key,
                    "Производство остановлено: " + parameterErrors[0],
                    runtime.EntityId),
            ];
        }

        var settings = CraftSettings.From(tier, runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        var balances = await runtime.World.GetBalancesAsync(stationId, ct);
        var hull = UInt128.Zero;
        foreach (var cell in runtime.AllCells)
            hull += cell.Mass;
        var tank = TankCapacity.Resolve(
            runtime.AllProperties, hull, runtime.Randomizer, runtime.Seed).Capacity;
        // Issue #19: крафт жжёт FuelAvailable = fill (включая установленную ячейку 101).
        var fuelAvailable = CraftCargo.FuelAvailable(
            station.TemplateName,
            balances,
            runtime.AllCells,
            settings.FuelSubstance,
            station.State,
            tank);
        if (!CraftMath.CanBurnFuel(fuelAvailable, settings.FuelPerHour))
            return [];

        var share = (int)CraftMath.SpeedSubstanceSharePermille(
            settings.SpeedSubstance,
            runtime.AllCells,
            activeProperty);
        var hourlyStep = CraftMath.ProgressStep(settings, runtime.Context.Channel, share);
        var progressStep = runtime.DtSeconds == 3600
            ? new AccumulatorStep(hourlyStep, 0)
            : CraftMath.ProgressStepDt(
                settings, runtime.Context.Channel, share, runtime.DtSeconds, order.ProgressRemainder);
        var step = progressStep.WholeDelta;
        if (runtime.DtSeconds != 3600)
            order.ProgressRemainder = progressStep.NewRemainder;
        if (hourlyStep == UInt128.Zero)
        {
            return
            [
                new EmitEventEffect(
                    key,
                    "Производство стоит: нулевой шаг прогресса.",
                    runtime.EntityId),
            ];
        }

        var effects = new List<MechanicEffect>();
        var fuelStep = runtime.DtSeconds == 3600
            ? new AccumulatorStep((UInt128)settings.FuelPerHour, 0)
            : IntegerRateAccumulator.Advance(
                (UInt128)settings.FuelPerHour, runtime.DtSeconds, order.FuelRemainder);
        if (runtime.DtSeconds != 3600)
            order.FuelRemainder = fuelStep.NewRemainder;
        var fuelAmount = fuelStep.WholeDelta;
        if (settings.FuelPerHour > 0 && fuelAmount > UInt128.Zero)
        {
            var freeSpace = CraftCargo.FreeSpace(
                station.TemplateName,
                runtime.AllProperties,
                balances,
                runtime.AllCells,
                runtime.Randomizer,
                runtime.Seed,
                station.State);
            var fuelFromCargo = !CraftCargo.IsShip(station.TemplateName)
                || new LedgerId(settings.FuelSubstance) != SubstanceLedgers.Protium;
            var space = fuelFromCargo
                ? CraftMath.SaturatingAdd(freeSpace, fuelAmount)
                : freeSpace;
            if (!CargoLedger.Fits(space, fuelAmount))
            {
                return
                [
                    new EmitEventEffect(
                        key,
                        "Трюм полон: отход сгорания не помещается.",
                        runtime.EntityId),
                ];
            }

            effects.Add(FuelConversion.SameEntity(
                runtime.EntityId,
                new LedgerId(settings.FuelSubstance),
                new LedgerId(settings.WasteSubstance),
                fuelAmount,
                DeterministicTransferId.BuildTurnOperationKey(
                    runtime.Turn,
                    400,
                    runtime.EntityId,
                    $"{key}:fuel")));
        }

        var progress = CraftMath.SaturatingAdd(
            CraftStateJson.MassOf(order.Progress),
            step);
        order.Progress = progress.ToString(CultureInfo.InvariantCulture);
        order.LastTickTurn = runtime.Turn;
        if (step == UInt128.Zero)
            return [new SetStateEffect(runtime.EntityId, key, CraftStateJson.Serialize(state))];

        var total = CraftStateJson.MassOf(order.TotalMass);
        var remaining = CraftMath.RemainingMass(total, progress);
        if (remaining > UInt128.Zero)
        {
            effects.Add(new SetStateEffect(runtime.EntityId, key, CraftStateJson.Serialize(state)));
            return effects;
        }

        if (!TryParseSnapshot(order, out var components, out var cells))
            return Abort(key, runtime, state, order, station, "снимок заказа повреждён");

        var placement = await CraftPlacementResolver.ResolveAsync(runtime, station, order.Category, ct);
        if (!placement.Success)
            return Abort(
                key,
                runtime,
                state,
                order,
                station,
                placement.Error ?? "нет свободной точки");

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
            cells,
            station.ControllerPlayerId is long controller && controller > 0
                ? (ulong)controller
                : null)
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

    private static IReadOnlyList<MechanicEffect> Abort(
        string key,
        MechanicRuntimeContext runtime,
        CraftState state,
        CraftOrder order,
        WorldEntityRecord? station,
        string reason)
    {
        var effects = new List<MechanicEffect>();
        if (station != null)
        {
            var transfers = new List<TransferEffect>();
            foreach (var pair in order.Components.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!uint.TryParse(pair.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ledgerId)
                    || !UInt128.TryParse(pair.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass)
                    || mass == UInt128.Zero)
                    continue;

                var ledger = new LedgerId(ledgerId);
                transfers.Add(new TransferEffect(
                    AccountId.From(SystemEntityIds.CraftEscrow, ledger),
                    AccountId.From(runtime.EntityId, ledger),
                    ledger,
                    mass));
            }

            if (transfers.Count > 0)
                effects.Add(new TransferBatchEffect(transfers));
        }

        state.Order = null;
        effects.Add(new SetStateEffect(runtime.EntityId, key, CraftStateJson.Serialize(state)));
        var message = station == null
            ? $"Производство «{order.BlueprintName}» остановлено: {reason}."
            : $"Производство «{order.BlueprintName}» остановлено: {reason}. Материалы возвращены из escrow.";
        effects.Add(new EmitEventEffect(key, message, runtime.EntityId));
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
