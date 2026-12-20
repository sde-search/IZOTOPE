using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Общая база механик добычи `mining.t1/t2/t3`: превью и часовой тик.</summary>
public abstract class MiningMechanicBase : IAsyncTurnMechanic
{
    public const string Unit = "квант/ч";

    public abstract int Tier { get; }
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }

    public IReadOnlyList<MechanicParameter> Parameters => MiningSettings.SchemaFor(Tier);

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = MiningSettings.From(Tier, context.Parameters, context.Randomizer, context.Seed);
        return MechanicResult.Number(MiningMath.RatePerHour(settings, context.Channel), Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        MiningSettings.Validate(Tier, parameters);

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context) => [];

    public async Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext runtime,
        CancellationToken ct = default)
    {
        var state = MiningStateJson.Parse(runtime.StateJson);
        if (!state.Enabled || state.LastTickTurn >= runtime.Turn)
            return [];

        var activeProperty = runtime.AllProperties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader), Key, StringComparison.Ordinal));
        if (activeProperty == null)
            return [];

        var settings = MiningSettings.From(
            Tier, runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        var share = MiningMath.PowerSharePermille(settings, runtime.AllCells, activeProperty);
        var radiusUnits = MiningMath.StarRadiusUnits(settings, share);
        if (radiusUnits <= 0)
            return [];

        var minerId = checked((long)runtime.EntityId.Value);
        var miner = await runtime.World.GetEntityAsync(minerId, ct);
        if (miner == null)
            return [];

        var destination = await MiningDestinationResolver.ResolveAsync(
            runtime.World,
            miner,
            runtime.AllProperties,
            runtime.AllCells,
            runtime.Context.TotalMass,
            runtime.Randomizer,
            runtime.Seed,
            ct);
        if (destination.Kind == MiningDestination.NoneKind)
            return [];

        var limited = destination.Kind == MiningDestination.OwnCargo;
        if (limited && destination.Free == UInt128.Zero)
            return [];

        var selected = MiningSubstances.ResolveSelected(Tier, state.SelectedSubstance);
        if (selected == null)
            return [];

        var resolved = await MiningTargetResolver.ResolveAsync(
            runtime.World, miner, settings, radiusUnits, selected, ct);
        if (resolved == null)
        {
            return await MiningTargetCleanup.EmptyTargetCleanupAsync(
                runtime.World,
                runtime.EntityId,
                Key,
                miner,
                settings,
                radiusUnits,
                state,
                runtime.Turn,
                ct);
        }

        var target = resolved.Value;
        if (target.DistanceFactorPermille <= 0)
            return [];

        var targetBalances = await runtime.World.GetBalancesAsync(target.Target.Id, ct);
        var available = targetBalances.GetValueOrDefault(selected.Value);
        if (available == UInt128.Zero)
            return [];

        var numerator = MiningMath.EffectiveNumerator(
            settings.RatePerHour,
            runtime.Context.Channel.EfficiencyPermille,
            target.DistanceFactorPermille);
        if (numerator == UInt128.Zero)
            return [];

        var (planned, newProgress) = runtime.DtSeconds == 3600
            ? MiningMath.Accumulate(state.Progress, numerator)
            : MiningMath.AccumulateDt(state.Progress, numerator, runtime.DtSeconds);
        // Обрезка planned по свободному трюму или остатку цели намеренная:
        // недополученные целые кванты — «несостоявшаяся добыча», в прогресс не возвращаются.
        var amount = planned;
        if (limited && destination.Free < amount)
            amount = destination.Free;
        if (available < amount)
            amount = available;

        if (amount == UInt128.Zero)
        {
            return newProgress != state.Progress
                ? [StateEffect(runtime, state, newProgress)]
                : [];
        }

        var effects = new List<MechanicEffect>
        {
            new TransferEffect(
                AccountId.From(new EntityId((ulong)target.Target.Id), selected.Value),
                AccountId.From(new EntityId((ulong)destination.EntityId!.Value), selected.Value),
                selected.Value,
                amount),
            StateEffect(runtime, state, newProgress),
        };

        if (available == amount
            && targetBalances.All(pair =>
                pair.Key == selected.Value || pair.Value == UInt128.Zero)
            && await MiningTargetCleanup.CanDeleteTargetAsync(runtime.World, target.Target, ct))
        {
            effects.Add(new DeleteEntityEffect(new EntityId((ulong)target.Target.Id)));
        }

        await MiningTargetCleanup.AppendEmptyNearestDeletionAsync(
            runtime.World, miner, settings, radiusUnits, target.Target.Id, effects, ct);
        return effects;
    }

    private SetStateEffect StateEffect(
        MechanicRuntimeContext runtime,
        MiningState state,
        UInt128 progress) =>
        new(
            runtime.EntityId,
            Key,
            MiningStateJson.Serialize(new MiningState(
                runtime.Turn, progress, state.Enabled, state.SelectedSubstance)));
}
