using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;

namespace Izotope.Server.Realtime;

/// <summary>Строит entity.cargo.delta по эффектам команды и фактическим балансам.</summary>
public static class RealtimeCargoPayloadBuilder
{
    public static async Task<CargoDeltaPayload?> BuildAsync(
        long entityId,
        WorldRepository? world,
        PropertyFileStore? properties,
        ILedgerService? ledger,
        IShipStatsProvider? shipStats,
        IReadOnlyList<MechanicEffect> effects,
        string reason,
        CancellationToken ct = default)
    {
        if (world == null || properties == null || ledger == null)
            return null;

        var record = await world.GetEntityWithSlotsAsync(entityId, ct);
        var node = BlueprintSerializer.Deserialize(record?.SlotsJson);
        var installed = node == null
            ? new Dictionary<LedgerId, UInt128>()
            : BlueprintValidator.FlattenTotalMaterials(node);
        var hullCapacity = node == null
            ? UInt128.Zero
            : CargoHoldMath.Capacity(node, MaterialTraitRegistry.Default);
        var catalog = properties.Catalog();
        var attached = record == null
            ? []
            : record.Properties
                .Select(id => catalog.GetValueOrDefault(id))
                .Where(property => property != null)
                .Select(property => property!)
                .ToList();
        var capacity = CargoCapacity.Resolve(
            attached, hullCapacity, Randomizer.Default, (ulong)entityId).Capacity;
        var balances = await BalancesAsync(entityId, ledger, ct);
        var stats = shipStats != null ? await shipStats.GetShipStatsAsync(entityId, ct) : null;
        var tankCap = stats != null
            ? stats.TankCapacity
            : new UInt128(0, FuelPhysics.DefaultTankCapacity);
        var fuel = FuelTankFill.Reserve(record?.State, balances, installed, tankCap);
        var stacks = CargoBook.Stacks(balances, installed, fuel);
        var used = CargoBook.Used(stacks);
        var changes = Changes(entityId, effects, reason, balances);

        return new CargoDeltaPayload
        {
            EntityId = entityId.ToString(CultureInfo.InvariantCulture),
            Capacity = capacity.ToString(CultureInfo.InvariantCulture),
            Used = used.ToString(CultureInfo.InvariantCulture),
            OverCapacity = used > capacity,
            Changes = changes,
        };
    }

    private static async Task<IReadOnlyDictionary<LedgerId, UInt128>> BalancesAsync(
        long entityId,
        ILedgerService ledger,
        CancellationToken ct)
    {
        var ship = new EntityId((ulong)entityId);
        var accounts = SubstanceLedgers.AllSubstances
            .Select(id => AccountId.From(ship, id))
            .ToList();
        var posted = await ledger.GetBalancesAsync(accounts);
        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            if (posted.TryGetValue(AccountId.From(ship, id), out var mass))
                result[id] = mass.Value;
        }

        return result;
    }

    private static IReadOnlyList<CargoDeltaLine> Changes(
        long entityId,
        IReadOnlyList<MechanicEffect> effects,
        string reason,
        IReadOnlyDictionary<LedgerId, UInt128> balances)
    {
        var positive = new Dictionary<uint, UInt128>();
        var negative = new Dictionary<uint, UInt128>();
        var reasons = new Dictionary<uint, string>();

        void Add(LedgerId ledger, bool incoming, UInt128 amount)
        {
            if (amount == UInt128.Zero)
                return;
            var map = incoming ? positive : negative;
            map[ledger.Value] = map.GetValueOrDefault(ledger.Value) + amount;
            reasons.TryAdd(ledger.Value, reason);
        }

        void ApplyTransfer(TransferEffect transfer)
        {
            if (transfer.Amount == UInt128.Zero)
                return;
            if (transfer.From.GetEntityId().Value == (ulong)entityId)
                Add(transfer.Asset, false, transfer.Amount);
            if (transfer.To.GetEntityId().Value == (ulong)entityId)
                Add(transfer.Asset, true, transfer.Amount);
        }

        foreach (var effect in effects)
        {
            switch (effect)
            {
                case TransferEffect transfer:
                    ApplyTransfer(transfer);
                    break;
                case TransferBatchEffect batch:
                    foreach (var item in batch.Transfers)
                        ApplyTransfer(item);
                    break;
                case ConvertSubstanceEffect convert:
                    if (convert.Entity.Value == (ulong)entityId)
                    {
                        Add(convert.From, false, convert.Amount);
                        Add(convert.To, true, convert.Amount);
                    }

                    break;
                case BuildEntityEffect build:
                    var source = build.ComponentsFrom ?? build.Builder;
                    if (source.Value == (ulong)entityId)
                    {
                        foreach (var pair in build.Components)
                            Add(new LedgerId(pair.Key), false, pair.Value);
                    }

                    break;
            }
        }

        var result = new List<CargoDeltaLine>();
        foreach (var ledgerId in positive.Keys.Concat(negative.Keys).Distinct().OrderBy(id => id))
        {
            var pos = positive.GetValueOrDefault(ledgerId);
            var neg = negative.GetValueOrDefault(ledgerId);
            var delta = pos >= neg
                ? "+" + (pos - neg).ToString(CultureInfo.InvariantCulture)
                : "-" + (neg - pos).ToString(CultureInfo.InvariantCulture);
            var ledger = new LedgerId(ledgerId);
            result.Add(new CargoDeltaLine
            {
                LedgerId = ledgerId,
                Name = SubstanceNames.GetName(ledger),
                Delta = delta,
                Balance = balances.GetValueOrDefault(ledger).ToString(CultureInfo.InvariantCulture),
                Reason = reasons.GetValueOrDefault(ledgerId),
            });
        }

        return result;
    }
}
