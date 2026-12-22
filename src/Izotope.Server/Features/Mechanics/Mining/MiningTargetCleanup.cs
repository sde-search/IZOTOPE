using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Удаление пустых целей добычи: только без свойств, детей и чужих построек.</summary>
internal static class MiningTargetCleanup
{
    public static async Task<IReadOnlyList<MechanicEffect>> EmptyTargetCleanupAsync(
        IWorldView world,
        EntityId minerEntityId,
        string key,
        WorldEntityRecord miner,
        MiningSettings settings,
        long radiusUnits,
        MiningState state,
        long turn,
        CancellationToken ct)
    {
        var nearest = await MiningTargetResolver.ResolveAsync(
            world, miner, settings, radiusUnits, null, ct);
        if (nearest == null)
            return [];

        var balances = await world.GetBalancesAsync(nearest.Value.Target.Id, ct);
        if (!IsEmpty(balances))
            return [];
        if (!await CanDeleteTargetAsync(world, nearest.Value.Target, ct))
            return [];

        return
        [
            new SetStateEffect(
                minerEntityId,
                key,
                MiningStateJson.Serialize(new MiningState(
                    turn, state.Progress, state.Enabled, state.SelectedSubstance))),
            new DeleteEntityEffect(new EntityId((ulong)nearest.Value.Target.Id)),
        ];
    }

    public static async Task AppendEmptyNearestDeletionAsync(
        IWorldView world,
        WorldEntityRecord miner,
        MiningSettings settings,
        long radiusUnits,
        long minedTargetId,
        List<MechanicEffect> effects,
        CancellationToken ct)
    {
        var nearest = await MiningTargetResolver.ResolveAsync(
            world, miner, settings, radiusUnits, null, ct);
        if (nearest == null || nearest.Value.Target.Id == minedTargetId)
            return;

        var balances = await world.GetBalancesAsync(nearest.Value.Target.Id, ct);
        if (!IsEmpty(balances))
            return;
        if (!await CanDeleteTargetAsync(world, nearest.Value.Target, ct))
            return;

        effects.Add(new DeleteEntityEffect(new EntityId((ulong)nearest.Value.Target.Id)));
    }

    public static bool IsEmpty(IReadOnlyDictionary<LedgerId, UInt128> balances) =>
        balances.Count > 0 && balances.Values.All(value => value == UInt128.Zero);

    public static async Task<bool> CanDeleteTargetAsync(
        IWorldView world,
        WorldEntityRecord target,
        CancellationToken ct)
    {
        if (target.Properties.Count > 0)
            return false;
        if (MiningMath.IsCivilization(target.TemplateName))
            return false;
        if (!MiningMath.IsStar(target.TemplateName)
            && !MiningMath.IsPlanet(target.TemplateName)
            && target.ControllerPlayerId != null)
            return false;
        return !await world.HasChildrenAsync(target.Id, ct);
    }
}
