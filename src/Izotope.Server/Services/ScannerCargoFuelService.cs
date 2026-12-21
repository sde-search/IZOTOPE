using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Расход Protium 101 на импульс сканера строго из трюма (Issue #71).
/// Бак (state["fuel.tank"]) не изменяется; при отсутствии трюма или нехватке
/// свободного протия списание не выполняется.
/// </summary>
public sealed class ScannerCargoFuelService
{
    private readonly WorldRepository? _world;
    private readonly PropertyFileStore? _properties;
    private readonly ILedgerService? _ledger;
    private readonly ShipStatsProvider? _shipStats;
    private readonly ShipFuelProfile? _fuelProfile;

    public ScannerCargoFuelService(
        WorldRepository? world = null,
        PropertyFileStore? properties = null,
        ILedgerService? ledger = null,
        ShipStatsProvider? shipStats = null,
        ShipFuelProfile? fuelProfile = null)
    {
        _world = world;
        _properties = properties;
        _ledger = ledger;
        _shipStats = shipStats;
        _fuelProfile = fuelProfile;
    }

    public enum SpendStatus
    {
        Ok,
        Unavailable,
        NoCargo,
        Insufficient,
    }

    public sealed record Quote(
        bool EntityFound,
        bool LedgerAvailable,
        bool HasCargo,
        bool HasTank,
        UInt128 Fill,
        UInt128 CargoProtium,
        UInt128 InstalledProtium,
        UInt128 BalanceProtium,
        UInt128 TankCapacity,
        UInt128 PulseCost,
        LedgerId BurnLedger,
        LedgerId WasteLedger);

    public sealed record SpendResult(
        SpendStatus Status,
        UInt128 Cost,
        UInt128 CargoProtium,
        UInt128 CargoProtiumBefore,
        bool HasCargo,
        bool HasTank);

    public async Task<Quote> GetQuoteAsync(long entityId, CancellationToken ct = default)
    {
        var settings = FuelSettings.Default;
        if (_fuelProfile != null)
            settings = (await _fuelProfile.GetAsync(entityId, ct)).Settings;

        var stats = _shipStats != null
            ? await _shipStats.GetShipStatsAsync(entityId, ct)
            : null;
        var entity = _world != null
            ? await _world.GetEntityWithSlotsAsync(entityId, ct)
            : null;
        var attached = Attached(entity);
        var node = BlueprintSerializer.Deserialize(entity?.SlotsJson);
        var materials = node == null
            ? new Dictionary<LedgerId, UInt128>()
            : BlueprintValidator.FlattenTotalMaterials(node);
        var installed101 = materials.GetValueOrDefault(SubstanceLedgers.Protium);
        var hullTank = stats?.TankCapacity
            ?? EntityStatsCalculator.Default
                .Calculate(node ?? new SlotNode { BlueprintId = "" })
                .TankCapacity;

        UInt128 balance101 = UInt128.Zero;
        if (_ledger != null)
        {
            var account = AccountId.From(
                new EntityId((ulong)entityId), SubstanceLedgers.Protium);
            balance101 = (await _ledger.GetBalanceAsync(account)).Value;
        }

        var spec = stats?.ScannerSpec ?? ScannerSpec.Basic;
        var cost = ScannerPhysics.ComputePulseEnergyCost(spec, FuelMath.PulseCost(settings));
        var fuel = ScannerCargoFuelMath.Resolve(
            attached, entity?.State, balance101, installed101, hullTank,
            Randomizer.Default, (ulong)entityId);
        var tankCapacity = stats?.TankCapacity
            ?? TankCapacity.Resolve(attached, hullTank, Randomizer.Default, (ulong)entityId).Capacity;

        return new Quote(
            EntityFound: entity != null,
            LedgerAvailable: _ledger != null,
            HasCargo: fuel.HasCargo,
            HasTank: fuel.HasTank,
            Fill: fuel.Fill,
            CargoProtium: fuel.CargoProtium,
            InstalledProtium: installed101,
            BalanceProtium: balance101,
            TankCapacity: tankCapacity,
            PulseCost: cost,
            BurnLedger: SubstanceLedgers.Protium,
            WasteLedger: SubstanceLedgers.Slag);
    }

    public async Task<SpendResult> SpendPulseAsync(
        long entityId,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_ledger == null || _world == null || _properties == null)
        {
            return new SpendResult(
                SpendStatus.Unavailable, UInt128.Zero, UInt128.Zero, UInt128.Zero, false, false);
        }

        var quote = await GetQuoteAsync(entityId, ct);
        if (!quote.EntityFound)
        {
            return new SpendResult(
                SpendStatus.Unavailable, quote.PulseCost, quote.CargoProtium,
                quote.CargoProtium, quote.HasCargo, quote.HasTank);
        }

        if (!quote.HasCargo)
        {
            return new SpendResult(
                SpendStatus.NoCargo, quote.PulseCost, quote.CargoProtium,
                quote.CargoProtium, false, quote.HasTank);
        }

        var freeCargo = CargoLedger.Free(quote.BalanceProtium, quote.InstalledProtium);
        if (quote.PulseCost > quote.CargoProtium || quote.PulseCost > freeCargo)
        {
            return new SpendResult(
                SpendStatus.Insufficient, quote.PulseCost, quote.CargoProtium,
                quote.CargoProtium, true, quote.HasTank);
        }

        if (quote.PulseCost > UInt128.Zero)
        {
            var eid = new EntityId((ulong)entityId);
            await _ledger.ConvertSubstanceAsync(
                debitEntity: eid,
                debitLedger: SubstanceLedgers.Protium,
                creditEntity: eid,
                creditLedger: SubstanceLedgers.Slag,
                amount: new QuantumMass(quote.PulseCost),
                idempotencyKey: idempotencyKey);
        }

        return new SpendResult(
            SpendStatus.Ok,
            quote.PulseCost,
            quote.CargoProtium - quote.PulseCost,
            quote.CargoProtium,
            true,
            quote.HasTank);
    }

    private IReadOnlyList<GameProperty> Attached(WorldEntityRecord? entity)
    {
        if (entity == null || _properties == null)
            return [];

        var catalog = _properties.Catalog();
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }

        return result;
    }
}
