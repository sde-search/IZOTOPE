using Izotope.Core.Storage;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Mechanics.Fuel;

namespace Izotope.Server.Services;

/// <summary>
/// Топливный профиль корабля: FuelSettings из свойства `fuel`, модификаторы
/// из свойств `fuel.economy` (складываются) плюс глобальные из DI,
/// и масса/груз для закона расхода. При `mass_mode = off` балансы не читаются.
/// </summary>
public sealed class ShipFuelProfile
{
    private readonly WorldRepository? _worldRepo;
    private readonly PropertyFileStore? _properties;
    private readonly ILedgerService? _ledger;
    private readonly IReadOnlyList<IFuelConsumptionModifier> _globalModifiers;

    public ShipFuelProfile(
        WorldRepository? worldRepo = null,
        PropertyFileStore? properties = null,
        ILedgerService? ledger = null,
        IEnumerable<IFuelConsumptionModifier>? globalModifiers = null)
    {
        _worldRepo = worldRepo;
        _properties = properties;
        _ledger = ledger;
        _globalModifiers = (globalModifiers ?? []).ToList();
    }

    public async Task<ShipFuelProfileData> GetAsync(long shipId, CancellationToken ct = default)
    {
        if (_worldRepo == null || _properties == null)
            return new ShipFuelProfileData(
                FuelSettings.Default, _globalModifiers, UInt128.Zero, UInt128.Zero, UInt128.Zero);

        var record = await _worldRepo.GetEntityWithSlotsAsync(shipId, ct);
        if (record == null)
            return new ShipFuelProfileData(
                FuelSettings.Default, _globalModifiers, UInt128.Zero, UInt128.Zero, UInt128.Zero);

        var catalog = _properties.Catalog();
        var properties = record.Properties
            .Select(id => catalog.GetValueOrDefault(id))
            .Where(property => property != null)
            .Select(property => property!)
            .ToList();

        var settings = FuelSettings.Resolve(properties, Randomizer.Default, (ulong)shipId);
        var isModule = string.Equals(record.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal);
        var hasFuelProperty = properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader), FuelSettings.Key, StringComparison.Ordinal));
        if (isModule && !hasFuelProperty)
            settings = settings with { BurnPerHour = 0, HarvestSilence = 0, HarvestActive = 0 };
        var modifiers = new List<IFuelConsumptionModifier>(_globalModifiers);
        foreach (var property in properties)
        {
            if (!string.Equals(
                    PropertyRules.NormalizeKey(property.Reader),
                    FuelEconomyMechanic.KeyName,
                    StringComparison.Ordinal))
                continue;

            modifiers.Add(new PermilleFuelModifier(
                FuelEconomyMechanic.Delta(property.Parameters, Randomizer.Default, (ulong)shipId)));
        }

        if (settings.MassMode == FuelSettings.OffMassMode)
            return new ShipFuelProfileData(
                settings, modifiers, UInt128.Zero, UInt128.Zero, UInt128.Zero, record.State);

        var node = BlueprintSerializer.Deserialize(record.SlotsJson)
            ?? new SlotNode { BlueprintId = record.BlueprintId ?? "" };
        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        var mountedMass = isModule ? UInt128.Zero : await ModuleMass.ForShipAsync(_worldRepo, shipId, ct);
        UInt128 slotsMass = mountedMass;
        foreach (var fill in materials.Values)
            slotsMass += fill;

        var balances = _ledger != null
            ? await BalancesAsync(shipId, ct)
            : new Dictionary<LedgerId, UInt128>();

        UInt128 totalMass = slotsMass;
        if (balances.Count > 0)
        {
            totalMass = mountedMass;
            foreach (var balance in balances.Values)
                totalMass += balance;
        }

        var hull = EntityStatsCalculator.Default.Calculate(node);
        var tank = TankCapacity.Resolve(
            properties, hull.TankCapacity, Randomizer.Default, (ulong)shipId).Capacity;
        // Issue #19: профиль массы/расхода берёт fill (включая установленную ячейку 101).
        var fuel = FuelTankFill.Reserve(record.State, balances, materials, tank);

        var cargoMass = CargoBook.Used(CargoBook.Stacks(balances, materials, fuel));
        settings = settings.WithDryMass(slotsMass);
        var mass = settings.MassMode == "cargo" ? cargoMass : totalMass;

        return new ShipFuelProfileData(settings, modifiers, mass, totalMass, cargoMass, record.State);
    }

    private async Task<IReadOnlyDictionary<LedgerId, UInt128>> BalancesAsync(
        long shipId,
        CancellationToken ct)
    {
        var entity = new EntityId((ulong)shipId);
        var accounts = SubstanceLedgers.AllSubstances
            .Select(id => AccountId.From(entity, id))
            .ToList();
        var posted = await _ledger!.GetBalancesAsync(accounts);
        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var id in SubstanceLedgers.AllSubstances)
            result[id] = posted.TryGetValue(AccountId.From(entity, id), out var mass)
                ? mass.Value
                : UInt128.Zero;
        return result;
    }
}
