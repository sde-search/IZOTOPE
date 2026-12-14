using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;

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
    private readonly TigerBeetleLedgerService? _ledger;

    public ShipStatsProvider(
        WorldRepository worldRepo,
        LabBlueprintFileStore? lab = null,
        PropertyFileStore? properties = null,
        TigerBeetleLedgerService? ledger = null)
    {
        _worldRepo = worldRepo;
        _lab = lab;
        _properties = properties;
        _ledger = ledger;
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

        var node = BlueprintSerializer.Deserialize(record.SlotsJson);
        if (node == null && !HasSpeed(properties))
            return DefaultStats();
        node ??= new SlotNode { BlueprintId = record.BlueprintId ?? "" };

        var massStats = EntityStatsCalculator.Default.Calculate(node);
        var balances = HasSpeed(properties) && _ledger != null
            ? await BalancesAsync(shipEntityId, ct)
            : new Dictionary<LedgerId, UInt128>();

        var profile = await ProfileAsync(node.BlueprintId, ct);
        var baseStats = BlueprintObjectStats.ForObject(massStats, profile);
        var tank = TankCapacity.Resolve(
            properties, baseStats.TankCapacity, Randomizer.Default, (ulong)shipEntityId);
        var tankStats = tank.Source == "property"
            ? WithTankCapacity(baseStats, tank.Capacity)
            : baseStats;
        var law = ComputeMaxSpeed(properties, node, balances, tankStats.TankCapacity, (ulong)shipEntityId);
        return law == null ? tankStats : WithSpeed(tankStats, law.Value);
    }

    /// <summary>Скорость по закону; null — свойства speed нет, нужен прежний путь.</summary>
    public static long? ComputeMaxSpeed(
        IReadOnlyList<GameProperty> properties,
        SlotNode node,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        UInt128 tankCapacity,
        ulong seed = 0)
    {
        var property = properties.FirstOrDefault(candidate => string.Equals(
            PropertyRules.NormalizeKey(candidate.Reader),
            "speed",
            StringComparison.Ordinal));
        if (property == null)
            return null;

        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        var useful = UsefulMass(materials, property);
        UInt128 slotsMass = UInt128.Zero;
        foreach (var fillMass in materials.Values)
            slotsMass += fillMass;

        UInt128 totalMass = slotsMass;
        if (balances.Count > 0)
        {
            totalMass = UInt128.Zero;
            foreach (var balance in balances.Values)
                totalMass += balance;
        }

        var fuel = balances.GetValueOrDefault(SubstanceLedgers.Protium);
        if (fuel > tankCapacity)
            fuel = tankCapacity;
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

    private static bool HasSpeed(IReadOnlyList<GameProperty> properties) =>
        properties.Any(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            "speed",
            StringComparison.Ordinal));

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
