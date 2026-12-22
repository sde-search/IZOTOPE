using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Mechanics.Disintegration;

/// <summary>Часовой/dt тик расщепления: проверка источника, расход шлака и выход протия.</summary>
internal static class DisintegrationTick
{
    public static async Task<IReadOnlyList<MechanicEffect>> AdvanceAsync(
        MechanicRuntimeContext runtime,
        IReadOnlyDictionary<string, GameProperty>? catalog,
        CancellationToken ct)
    {
        var key = DisintegrationRules.Key;
        var state = DisintegrationStateJson.Parse(runtime.StateJson);
        var order = state.Order;
        if (order == null || order.LastTickTurn >= runtime.Turn)
            return [];

        var deviceId = checked((long)runtime.EntityId.Value);
        var device = await runtime.World.GetEntityAsync(deviceId, ct);
        if (device == null)
        {
            state.Order = null;
            return [new SetStateEffect(runtime.EntityId, key, DisintegrationStateJson.Serialize(state))];
        }

        if (DisintegrationSettings.Validate(runtime.Context.Parameters).Count > 0)
            return Pause(runtime, state, order, "invalid_parameters");

        var settings = DisintegrationSettings.From(runtime.Context.Parameters);
        var rate = DisintegrationMath.EffectiveRatePerHour(
            settings.RatePerHour, runtime.Context.Channel.UsefulMass);
        if (rate <= 0)
            return Pause(runtime, state, order, "zero_rate");

        var resolved = await ResolveSourceAsync(runtime, device, order, ct);
        if (resolved.Source == null)
            return Pause(runtime, state, order, resolved.Reason ?? "source_out_of_range");

        var source = resolved.Source;
        var balances = await runtime.World.GetBalancesAsync(source.Id, ct);
        var inputLedger = new LedgerId(settings.InputSubstance);
        var outputLedger = new LedgerId(settings.OutputSubstance);
        var input = DisintegrationRules.FreeInput(source, inputLedger, balances, catalog);
        if (input.Available == UInt128.Zero)
            return Pause(runtime, state, order, "no_input");

        var step = IntegerRateAccumulator.Advance(
            (UInt128)rate, runtime.DtSeconds, order.RateRemainder);
        order.RateRemainder = step.NewRemainder;
        var remaining = DisintegrationStateJson.MassOf(order.Remaining);
        var amount = step.WholeDelta;
        if (amount > remaining) amount = remaining;
        if (amount > input.Available) amount = input.Available;
        order.LastTickTurn = runtime.Turn;
        order.PauseReason = null;

        if (amount == UInt128.Zero)
            return [new SetStateEffect(runtime.EntityId, key, DisintegrationStateJson.Serialize(state))];

        var (output, loss) = DisintegrationMath.Compute(amount, settings.YieldPermille);
        var effects = new List<MechanicEffect>();
        var sourceId = new EntityId((ulong)source.Id);
        if (output > UInt128.Zero)
        {
            effects.Add(new SetStateEffect(
                sourceId,
                FuelTankFill.StateKey,
                DisintegrationRules.FrozenTankState(source, balances, catalog)));
        }
        effects.Add(new ConvertSubstanceEffect(
            sourceId,
            inputLedger,
            outputLedger,
            output,
            DeterministicTransferId.BuildTurnOperationKey(
                runtime.Turn, 400, runtime.EntityId, key),
            loss));
        remaining -= amount;
        order.Remaining = remaining.ToString(CultureInfo.InvariantCulture);
        if (remaining == UInt128.Zero)
        {
            state.Order = null;
            effects.Add(new SetStateEffect(runtime.EntityId, key, DisintegrationStateJson.Serialize(state)));
            effects.Add(new EmitEventEffect(
                key,
                $"Расщепление завершено: получено {output} {SubstanceNames.GetName(outputLedger)}, "
                + $"потери {loss}.",
                runtime.EntityId));
            return effects;
        }
        effects.Add(new SetStateEffect(runtime.EntityId, key, DisintegrationStateJson.Serialize(state)));
        return effects;
    }

    private static async Task<(WorldEntityRecord? Source, string? Reason)> ResolveSourceAsync(
        MechanicRuntimeContext runtime,
        WorldEntityRecord device,
        DisintegrationOrder order,
        CancellationToken ct)
    {
        var sourceId = order.SourceEntityId;
        if (device.ParentEntityId is long parentId)
        {
            if (sourceId != parentId)
                return (null, "source_out_of_range");
            var parent = await runtime.World.GetEntityAsync(parentId, ct);
            return parent == null ? (null, "no_source") : (parent, null);
        }
        if (DisintegrationRules.IsShip(device.TemplateName))
        {
            if (sourceId != device.Id)
                return (null, "source_out_of_range");
            return (device, null);
        }
        if (sourceId <= 0)
            return (null, "source_out_of_range");
        var source = await runtime.World.GetEntityAsync(sourceId, ct);
        if (source == null)
            return (null, "source_out_of_range");
        if (!DisintegrationRules.SameOwner(device, source))
            return (null, "source_out_of_range");
        if (!DisintegrationRules.WithinSourceRadius(device, source))
            return (null, "source_out_of_range");
        return (source, null);
    }

    private static IReadOnlyList<MechanicEffect> Pause(
        MechanicRuntimeContext runtime,
        DisintegrationState state,
        DisintegrationOrder order,
        string reason)
    {
        if (string.Equals(order.PauseReason, reason, StringComparison.Ordinal))
            return [];
        order.PauseReason = reason;
        order.LastTickTurn = runtime.Turn;
        return [new SetStateEffect(
            runtime.EntityId, DisintegrationRules.Key, DisintegrationStateJson.Serialize(state))];
    }
}
