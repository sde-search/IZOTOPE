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
        if (!state.Enabled)
            return [];
        if (state.LastTickTurn >= runtime.Turn)
            return [];

        var activeProperty = runtime.AllProperties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            Key,
            StringComparison.Ordinal));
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

        var resolved = await MiningTargetResolver.ResolveAsync(
            runtime.World, miner, settings, radiusUnits, ct);
        if (resolved == null)
            return [];

        var target = resolved.Value;
        if (target.DistanceFactorPermille <= 0)
            return [];

        var targetBalances = await runtime.World.GetBalancesAsync(target.Target.Id, ct);
        if (targetBalances.Count > 0
            && targetBalances.Values.All(value => value == UInt128.Zero))
        {
            if (!CanDeleteTarget(target.Target))
                return [];

            return
            [
                new SetStateEffect(
                    runtime.EntityId,
                    Key,
                    MiningStateJson.Serialize(new MiningState(runtime.Turn, state.Progress, state.Enabled))),
                new DeleteEntityEffect(new EntityId((ulong)target.Target.Id)),
            ];
        }

        var picked = MiningMath.PickSubstance(Tier, targetBalances, settings.SubstancePick);
        if (picked == null)
            return [];

        var available = targetBalances.GetValueOrDefault(picked.Value);
        if (available == UInt128.Zero)
            return [];

        var numerator = MiningMath.EffectiveNumerator(
            settings.RatePerHour,
            runtime.Context.Channel.EfficiencyPermille,
            target.DistanceFactorPermille);
        if (numerator == UInt128.Zero)
            return [];

        var (planned, newProgress) = MiningMath.Accumulate(state.Progress, numerator);
        var amount = planned;
        if (limited && destination.Free < amount)
            amount = destination.Free;
        if (available < amount)
            amount = available;

        if (amount == UInt128.Zero)
        {
            return newProgress != state.Progress
                ? [new SetStateEffect(
                    runtime.EntityId,
                    Key,
                    MiningStateJson.Serialize(new MiningState(runtime.Turn, newProgress, state.Enabled)))]
                : [];
        }

        var effects = new List<MechanicEffect>
        {
            new TransferEffect(
                AccountId.From(new EntityId((ulong)target.Target.Id), picked.Value),
                AccountId.From(new EntityId((ulong)destination.EntityId!.Value), picked.Value),
                picked.Value,
                amount),
            new SetStateEffect(
                runtime.EntityId,
                Key,
                MiningStateJson.Serialize(new MiningState(runtime.Turn, newProgress, state.Enabled))),
        };

        if (available == amount
            && targetBalances.All(pair =>
                pair.Key == picked.Value || pair.Value == UInt128.Zero)
            && CanDeleteTarget(target.Target))
        {
            effects.Add(new DeleteEntityEffect(new EntityId((ulong)target.Target.Id)));
        }

        return effects;
    }

    private static bool CanDeleteTarget(WorldEntityRecord target) =>
        MiningMath.IsStar(target.TemplateName)
        || MiningMath.IsPlanet(target.TemplateName)
        || (target.ControllerPlayerId == null && target.Properties.Count == 0);
}
