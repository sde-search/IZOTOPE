using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

public sealed partial class ModuleContainerService
{
    private IReadOnlyDictionary<string, GameProperty> Catalog() =>
        _properties?.Catalog() ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);

    private static IReadOnlyList<GameProperty> Attached(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }
        return result;
    }

    private static bool HasReader(IReadOnlyList<GameProperty> attached, string key) =>
        attached.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader), key, StringComparison.Ordinal));

    private static IReadOnlyDictionary<LedgerId, UInt128> Installed(WorldEntityRecord entity)
    {
        var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
        if (node == null)
            return new Dictionary<LedgerId, UInt128>();
        return BlueprintValidator.FlattenTotalMaterials(node);
    }

    private async Task<Dictionary<LedgerId, UInt128>> BalancesAsync(long entityId, CancellationToken ct)
    {
        var result = new Dictionary<LedgerId, UInt128>();
        if (_ledger == null)
            return result;
        var eid = new EntityId((ulong)entityId);
        var accounts = SubstanceLedgers.AllSubstances
            .Select(id => AccountId.From(eid, id))
            .ToList();
        var posted = await _ledger.GetBalancesAsync(accounts);
        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            if (posted.TryGetValue(AccountId.From(eid, id), out var mass) && mass.Value > UInt128.Zero)
                result[id] = mass.Value;
        }
        return result;
    }

    private static UInt128 CapacityOf(
        WorldEntityRecord entity,
        IReadOnlyList<GameProperty> attached,
        IReadOnlyDictionary<LedgerId, UInt128> installed)
    {
        var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
        var hull = node == null ? UInt128.Zero : CargoHoldMath.Capacity(node, MaterialTraitRegistry.Default);
        _ = installed;
        return CargoCapacity.Resolve(attached, hull, Randomizer.Default, (ulong)entity.Id).Capacity;
    }

    private async Task<StacksInfo> LoadStacksAsync(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog,
        CancellationToken ct)
    {
        var attached = Attached(entity, catalog);
        var installed = Installed(entity);
        var balances = await BalancesAsync(entity.Id, ct);
        var stats = _shipStats != null ? await _shipStats.GetShipStatsAsync(entity.Id, ct) : null;
        var hull = BlueprintSerializer.Deserialize(entity.SlotsJson) is { } node
            ? CargoHoldMath.Capacity(node, MaterialTraitRegistry.Default)
            : UInt128.Zero;
        var tankCapacity = stats?.TankCapacity
            ?? TankCapacity.Resolve(attached, hull, Randomizer.Default, (ulong)entity.Id).Capacity;
        var fuelReserve = FuelTankFill.Reserve(entity.State, balances, installed, tankCapacity);
        var stacks = CargoBook.Stacks(balances, installed, fuelReserve);
        var used = CargoBook.Used(stacks);
        var capacity = CapacityOf(entity, attached, installed);
        return new StacksInfo(stacks, balances, installed, used, capacity);
    }

    private static UInt128 FreeAmount(StacksInfo info, LedgerId ledger)
    {
        var sum = UInt128.Zero;
        foreach (var stack in info.Stacks)
        {
            if (stack.Ledger == ledger)
                sum += stack.Amount;
        }
        return sum;
    }

    private static IReadOnlyList<TransferredLine> TransferredLines(
        IReadOnlyList<(LedgerId Ledger, UInt128 Amount)> items) =>
        items.Select(item => new TransferredLine(
            item.Ledger.Value, SubstanceNames.GetName(item.Ledger), item.Amount)).ToList();

    private static bool TryParseLedger(string? raw, out LedgerId ledger)
    {
        ledger = default;
        if (!uint.TryParse(raw?.Trim(), out var value))
            return false;
        var candidate = new LedgerId(value);
        if (!SubstanceLedgers.AllSubstances.Contains(candidate))
            return false;
        ledger = candidate;
        return true;
    }

    private static bool TryParseAmount(string? raw, out UInt128 amount)
    {
        amount = UInt128.Zero;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        if (!UInt128.TryParse(raw.Trim(), out amount) || amount == UInt128.Zero)
            return false;
        return true;
    }

    private static bool TryAdd(UInt128 left, UInt128 right, out UInt128 sum)
    {
        if (right > UInt128.MaxValue - left)
        {
            sum = UInt128.MaxValue;
            return false;
        }
        sum = left + right;
        return true;
    }

    private static string FreeText(UInt128 used, UInt128 capacity) =>
        (capacity > used ? capacity - used : UInt128.Zero).ToString();

    private async Task<(long X, long Y)> CurrentCoordsAsync(WorldEntityRecord entity, CancellationToken ct)
    {
        if (_navigation != null)
        {
            var status = await _navigation.GetFullStatusAsync(entity.Id, ct);
            if (status != null)
                return (status.X, status.Y);
        }
        return (entity.X, entity.Y);
    }

    private async Task<(long X, long Y)?> FindFreePointAsync(
        long shipId, long containerId, long x, long y, CancellationToken ct)
    {
        if (_world == null)
            return null;
        try
        {
            return await CraftPlacement.NearestFreeAsync(
                x, y, true,
                async (cx, cy) =>
                {
                    var at = await _world.FindAtAsync(cx, cy, ct);
                    return at.Any(entity => entity.Id != shipId && entity.Id != containerId);
                });
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private async Task EmitCargoDeltaAsync(
        long shipId,
        IReadOnlyList<(LedgerId Ledger, UInt128 Amount, EntityId From, EntityId To)> transfers,
        string reason,
        CancellationToken ct)
    {
        if (_realtime == null || _world == null || _properties == null || _ledger == null || transfers.Count == 0)
            return;
        var effects = transfers
            .Select(item => (MechanicEffect)new TransferEffect(
                AccountId.From(item.From, item.Ledger),
                AccountId.From(item.To, item.Ledger),
                item.Ledger,
                item.Amount))
            .ToList();
        var payload = await RealtimeCargoPayloadBuilder.BuildAsync(
            shipId, _world, _properties, _ledger, _shipStats, effects, reason, ct);
        if (payload == null)
            return;
        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        _realtime.Enqueue(RealtimeStreams.Entity(shipId), turn, RealtimeEventTypes.CargoDelta, payload);
    }
}
