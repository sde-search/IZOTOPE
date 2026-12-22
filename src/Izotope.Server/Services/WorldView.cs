using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>Реализация IWorldView и поиска цели добычи поверх world_entities и Postgres-леджера.</summary>
public sealed class WorldView : IWorldView, IMiningTargetLookup
{
    private readonly WorldRepository _world;
    private readonly ILedgerService? _ledger;
    private readonly PlayerDiscoveryRepository? _discovery;

    public WorldView(
        WorldRepository world,
        ILedgerService? ledger = null,
        PlayerDiscoveryRepository? discovery = null)
    {
        _world = world;
        _ledger = ledger;
        _discovery = discovery;
    }

    public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
        _world.GetEntityWithSlotsAsync(entityId, ct);

    public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
        long x, long y, long radius, int limit, CancellationToken ct = default) =>
        _world.FindNearbyAsync(x, y, radius, limit, ct);

    public Task<IReadOnlyList<WorldEntityRecord>> FindAtAsync(
        long x, long y, CancellationToken ct = default) =>
        _world.FindAtAsync(x, y, ct);

    public Task<long?> FindPlayerShipIdAsync(
        long controllerPlayerId,
        CancellationToken ct = default) =>
        _world.FindPlayerShipIdAsync(controllerPlayerId, ct);

    public Task<WorldEntityRecord?> FindNearestAllowedTargetAsync(
        long minerId,
        long x,
        long y,
        long radius,
        string targetFilter,
        long? minerControllerId,
        LedgerId? substance = null,
        CancellationToken ct = default) =>
        _world.FindNearestAllowedTargetAsync(
            minerId, x, y, radius, targetFilter, minerControllerId, substance, ct);

    public Task<bool> HasChildrenAsync(long entityId, CancellationToken ct = default) =>
        _world.HasChildrenAsync(entityId, ct);

    public async Task<bool> IsEntityVisibleAsync(
        long entityId,
        long controllerPlayerId,
        CancellationToken ct = default)
    {
        if (controllerPlayerId <= 0)
            return false;
        var entity = await _world.GetEntityWithSlotsAsync(entityId, ct);
        if (entity == null)
            return false;
        if (entity.ControllerPlayerId == controllerPlayerId)
            return true;
        return _discovery != null
            && await _discovery.GetAsync(controllerPlayerId, entityId, ct) != null;
    }

    public async Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
        long entityId,
        CancellationToken ct = default)
    {
        var result = new Dictionary<LedgerId, UInt128>();
        if (_ledger == null)
            return result;

        var entity = new EntityId((ulong)entityId);
        var accounts = SubstanceLedgers.AllSubstances
            .Select(id => AccountId.From(entity, id))
            .ToList();
        var posted = await _ledger.GetBalancesAsync(accounts);
        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            result[id] = posted.TryGetValue(AccountId.From(entity, id), out var mass)
                ? mass.Value
                : UInt128.Zero;
        }

        return result;
    }
}
