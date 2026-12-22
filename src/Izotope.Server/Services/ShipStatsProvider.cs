using Izotope.Core.Storage;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Провайдер вычисляемых ТТХ корабля из его дерева слотов (world_entities.slots).
/// Если у корабля есть свойство `speed`, скорость считается законом SpeedMath;
/// иначе прежний EntityStatsCalculator/BlueprintObjectStats/фолбэк.
/// </summary>
public sealed class ShipStatsProvider : IShipStatsProvider
{
    private readonly WorldRepository _worldRepo;
    private readonly LabBlueprintFileStore? _lab;
    private readonly PropertyFileStore? _properties;
    private readonly ILedgerService? _ledger;
    private readonly MechanicRegistry? _mechanics;

    public ShipStatsProvider(
        WorldRepository worldRepo,
        LabBlueprintFileStore? lab = null,
        PropertyFileStore? properties = null,
        ILedgerService? ledger = null,
        MechanicRegistry? mechanics = null)
    {
        _worldRepo = worldRepo;
        _lab = lab;
        _properties = properties;
        _ledger = ledger;
        _mechanics = mechanics;
    }

    public async Task<EntityComputedStats> GetShipStatsAsync(long shipEntityId, CancellationToken ct = default)
    {
        var record = await _worldRepo.GetEntityWithSlotsAsync(shipEntityId, ct);
        if (record == null)
            return DefaultStats();

        var catalog = _properties?.Catalog()
            ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);
        var properties = record.Properties
            .Select(id => catalog.GetValueOrDefault(id))
            .Where(property => property != null)
            .Select(property => property!)
            .ToList();

        var isModule = string.Equals(record.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal);
        var speedProperty = SpeedPropertyOf(properties, _mechanics);
        var hasTankProperty = properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader), "tank", StringComparison.Ordinal));
        var node = BlueprintSerializer.Deserialize(record.SlotsJson);
        if (node == null && speedProperty == null)
        {
            if (!isModule)
                return DefaultStats();
            var fallbackTank = hasTankProperty
                ? TankCapacity.Resolve(properties, UInt128.Zero, Randomizer.Default, (ulong)shipEntityId).Capacity
                : UInt128.Zero;
            return WithSpeed(WithTankCapacity(DefaultStats(), fallbackTank), 0);
        }
        node ??= new SlotNode { BlueprintId = record.BlueprintId ?? "" };

        var mountedMass = isModule ? UInt128.Zero : await ModuleMass.ForShipAsync(_worldRepo, shipEntityId, ct);
        var rawMassStats = EntityStatsCalculator.Default.Calculate(node);
        var massStats = WithTotalMass(rawMassStats, rawMassStats.TotalMass + mountedMass);
        var balances = speedProperty != null && _ledger != null
            ? await BalancesAsync(shipEntityId, ct)
            : new Dictionary<LedgerId, UInt128>();

        var profile = await ProfileAsync(node.BlueprintId, ct);
        var baseStats = BlueprintObjectStats.ForObject(massStats, profile);
        var tank = TankCapacity.Resolve(
            properties, baseStats.TankCapacity, Randomizer.Default, (ulong)shipEntityId);
        var tankCapacity = isModule && !hasTankProperty ? UInt128.Zero : tank.Capacity;
        var tankStats = tank.Source == "property" || (isModule && !hasTankProperty)
            ? WithTankCapacity(baseStats, tankCapacity)
            : baseStats;
        var law = ComputeMaxSpeed(
            properties, node, balances, tankStats.TankCapacity, (ulong)shipEntityId, _mechanics, mountedMass);
        if (isModule && speedProperty == null)
            return WithSpeed(tankStats, 0);
        return law == null ? tankStats : WithSpeed(tankStats, law.Value);
    }

    /// <summary>Скорость по ISpeedLaw из реестра; null — закона нет, нужен прежний путь.</summary>
    public static long? ComputeMaxSpeed(
        IReadOnlyList<GameProperty> properties,
        SlotNode node,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        UInt128 tankCapacity,
        ulong seed = 0,
        MechanicRegistry? mechanics = null,
        UInt128 extraMass = default)
    {
        var property = SpeedPropertyOf(properties, mechanics);
        if (property == null)
            return null;

        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        var useful = UsefulMass(materials, property);
        UInt128 slotsMass = extraMass;
        foreach (var fillMass in materials.Values)
            slotsMass += fillMass;

        UInt128 totalMass = slotsMass;
        if (balances.Count > 0)
        {
            totalMass = extraMass;
            foreach (var balance in balances.Values)
                totalMass += balance;
        }

        // Issue #19: Reserve(null,...) считает fill из всего баланса 101 (включая установленную ячейку).
        var fuel = FuelTankFill.Reserve(null, balances, materials, tankCapacity);
        var cargo = CargoBook.Used(CargoBook.Stacks(balances, materials, fuel));
        var settings = SpeedSettings.From(property.Parameters, Randomizer.Default, seed);
        var mass = settings.MassMode switch
        {
            "dry" => slotsMass,
            "withoutCargo" => slotsMass + fuel,
            _ => totalMass,
        };

        return SpeedMath.Compute(settings, useful, mass, totalMass, cargo);
    }

    private static UInt128 UsefulMass(
        IReadOnlyDictionary<LedgerId, UInt128> materials,
        GameProperty property)
    {
        UInt128 useful = UInt128.Zero;
        foreach (var (ledger, mass) in materials)
        {
            var share = 0;
            foreach (var substance in property.Substances)
                share = Math.Max(share, SubstanceComposition.FeedSharePermille(ledger, substance));
            if (!SubstanceComposition.PassesThreshold(share))
                continue;
            useful += mass * (UInt128)share / (UInt128)SubstanceComposition.ShareScale;
        }

        return useful;
    }

    // Issue #9: канал скорости — ISpeedLaw в реестре, не литерал "speed"
    public static GameProperty? SpeedPropertyOf(
        IReadOnlyList<GameProperty> properties,
        MechanicRegistry? mechanics)
    {
        foreach (var property in properties)
        {
            var key = PropertyRules.NormalizeKey(property.Reader);
            if (key.Length == 0)
                continue;
            if (mechanics != null)
            {
                if (mechanics.Find(key) is ISpeedLaw)
                    return property;
                continue;
            }

            if (string.Equals(key, "speed", StringComparison.Ordinal))
                return property;
        }

        return null;
    }

    private async Task<IReadOnlyDictionary<LedgerId, UInt128>> BalancesAsync(
        long shipEntityId,
        CancellationToken ct)
    {
        var entity = new EntityId((ulong)shipEntityId);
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

    private static EntityComputedStats WithTankCapacity(EntityComputedStats stats, UInt128 capacity) => new()
    {
        TotalMass = stats.TotalMass,
        MaxSpeed = stats.MaxSpeed,
        TankCapacity = capacity,
        ScannerSpec = stats.ScannerSpec,
        FuelDeltaPermille = stats.FuelDeltaPermille,
        ShieldRating = stats.ShieldRating,
        BioSupportRating = stats.BioSupportRating,
    };

    private static EntityComputedStats WithSpeed(EntityComputedStats stats, long speed) => new()
    {
        TotalMass = stats.TotalMass,
        MaxSpeed = speed,
        TankCapacity = stats.TankCapacity,
        ScannerSpec = stats.ScannerSpec,
        FuelDeltaPermille = stats.FuelDeltaPermille,
        ShieldRating = stats.ShieldRating,
        BioSupportRating = stats.BioSupportRating,
    };

    private static EntityComputedStats WithTotalMass(EntityComputedStats stats, UInt128 totalMass) => new()
    {
        TotalMass = totalMass,
        MaxSpeed = stats.MaxSpeed,
        TankCapacity = stats.TankCapacity,
        ScannerSpec = stats.ScannerSpec,
        FuelDeltaPermille = stats.FuelDeltaPermille,
        ShieldRating = stats.ShieldRating,
        BioSupportRating = stats.BioSupportRating,
    };

    private async Task<BlueprintTraitSum> ProfileAsync(string blueprintId, CancellationToken ct)
    {
        if (CustomBlueprintId.IsLabId(blueprintId) && _lab != null)
        {
            var row = _lab.Find(blueprintId);
            var graph = row == null ? null : CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
            if (row != null && graph != null && BlueprintGraphRules.Validate(graph, row.Category).Count == 0)
                return BlueprintGraphRules.SumTraits(graph, MaterialTraitRegistry.Default);
        }

        var builtin = BlueprintRegistry.Default.Get(blueprintId);
        return builtin == null
            ? default
            : BlueprintGraphRules.FromMaterialSlots(builtin, MaterialTraitRegistry.Default);
    }

    private static EntityComputedStats DefaultStats() => new EntityComputedStatsBuilder().Build();
}
