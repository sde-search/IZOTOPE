using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Строит итоговый состав каждого тела: лабораторный чертёж (масштабирование)
/// или прежний шаблонный/региональный состав. Планировщик типов тел не видит.
/// </summary>
public static class GenesisComposition
{
    public static Dictionary<ulong, IReadOnlyDictionary<LedgerId, UInt128>> Build(
        GenesisConfig config,
        IReadOnlyList<WorldEntityRecord> entities,
        RegionalCompositionProfile? regionalProfile = null,
        LabBlueprintCatalog? labCatalog = null,
        IReadOnlyDictionary<ulong, UInt128>? targetMasses = null,
        IReadOnlyDictionary<string, GameProperty>? propertyCatalog = null)
    {
        var result = new Dictionary<ulong, IReadOnlyDictionary<LedgerId, UInt128>>();
        foreach (var entity in entities)
        {
            if (entity.TemplateName == EntityTemplates.Civilization)
                continue;

            var mass = targetMasses != null && targetMasses.TryGetValue((ulong)entity.Id, out var targetMass)
                ? targetMass
                : config.GetEntityMass(entity.TemplateName);
            if (mass == UInt128.Zero)
                continue;

            if (!string.IsNullOrWhiteSpace(entity.BlueprintId)
                && targetMasses != null
                && targetMasses.ContainsKey((ulong)entity.Id))
            {
                if (entity.BlueprintId == BlueprintRegistry.ShipStarterId)
                {
                    var starter = StarterShipBlueprintFactory.CreateStarterShip();
                    var starterComposition = BlueprintValidator.FlattenTotalMaterials(starter);
                    result[(ulong)entity.Id] = WithPlayerCargo(config, entity, starterComposition);
                    continue;
                }

                var byId = labCatalog?.Find(entity.BlueprintId);
                if (byId != null)
                {
                    var labComposition = WithPlayerCargo(config, entity, ComposeLab(
                        byId.Graph, mass, entity.TemplateName,
                        (ulong)config.Seed, (ulong)entity.Id, entity.BlueprintId ?? ""));
                    ValidateLabFuel(entity, byId.Graph, labComposition, propertyCatalog);
                    result[(ulong)entity.Id] = labComposition;
                    continue;
                }
            }

            var labEntry = entity.BlueprintId == null ? null : labCatalog?.Find(entity.BlueprintId);
            if (labEntry != null)
            {
                var labComposition = WithPlayerCargo(config, entity, ComposeLab(
                    labEntry.Graph, mass, entity.TemplateName,
                    (ulong)config.Seed, (ulong)entity.Id, entity.BlueprintId ?? ""));
                ValidateLabFuel(entity, labEntry.Graph, labComposition, propertyCatalog);
                result[(ulong)entity.Id] = labComposition;
                continue;
            }

            IReadOnlyList<(LedgerId Substance, ulong Weight)>? shares = null;
            if (regionalProfile != null)
                shares = regionalProfile.GetComposition(entity.TemplateName, entity.X, entity.Y);
            else if (EntityCompositions.ByTemplate.TryGetValue(entity.TemplateName, out var map))
                shares = map;

            if (shares == null || shares.Count == 0)
                continue;

            var weights = shares
                .Select(share => (share.Substance, (UInt128)share.Weight))
                .ToList();
            var composition = IntegerShareDistributor.DistributeExact(mass, weights);

            if (entity.TemplateName == EntityTemplates.PlayerShip)
            {
                var starter = UInt128.Parse(config.StarterShipProtium);
                if (starter > UInt128.Zero)
                    composition[SubstanceLedgers.Protium] =
                        composition.GetValueOrDefault(SubstanceLedgers.Protium, UInt128.Zero) + starter;
            }

            result[(ulong)entity.Id] = WithPlayerCargo(config, entity, composition);
        }

        return result;
    }

    /// <summary>Свободный стартовый груз получают только управляемые игроком корабли (1001 и агент 1002).</summary>
    private static IReadOnlyDictionary<LedgerId, UInt128> WithPlayerCargo(
        GenesisConfig config,
        WorldEntityRecord entity,
        IReadOnlyDictionary<LedgerId, UInt128> composition)
    {
        if (entity.ControllerPlayerId == null)
            return composition;

        var cargo = config.GetPlayerShipCargo();
        if (cargo.Count == 0)
            return composition;

        var withCargo = new Dictionary<LedgerId, UInt128>(composition);
        foreach (var (ledger, amount) in cargo)
            withCargo[ledger] = withCargo.GetValueOrDefault(ledger, UInt128.Zero) + amount;
        return withCargo;
    }

    private static void ValidateLabFuel(
        WorldEntityRecord entity,
        BlueprintGraph graph,
        IReadOnlyDictionary<LedgerId, UInt128> composition,
        IReadOnlyDictionary<string, GameProperty>? propertyCatalog)
    {
        if (propertyCatalog == null || entity.Properties.Count == 0)
            return;

        var properties = entity.Properties
            .Select(id => propertyCatalog.GetValueOrDefault(id))
            .Where(property => property != null)
            .Select(property => property!)
            .ToList();
        if (properties.Count == 0)
            return;

        var hull = EntityStatsCalculator.Default
            .Calculate(BlueprintGraphRules.ToSlotNode(graph, entity.BlueprintId ?? ""))
            .TankCapacity;
        var errors = FuelCapacityRules.Validate(composition, properties, hull, (ulong)entity.Id);
        if (errors.Count > 0)
            throw new InvalidOperationException(
                $"{entity.BlueprintId}: {errors[0]}");
    }

    /// <summary>Корабль обязан прийти в слоты без потерь остатка: количества выровнены по партиям рецептов.</summary>
    private static IReadOnlyDictionary<LedgerId, UInt128> ComposeLab(
        BlueprintGraph graph,
        UInt128 mass,
        string templateName,
        ulong worldSeed,
        ulong entityId,
        string blueprintId) =>
        templateName == EntityTemplates.Ship
            ? LabBlueprintCatalog.ComposeAligned(graph, mass, worldSeed, entityId, blueprintId)
            : LabBlueprintCatalog.Compose(graph, mass, worldSeed, entityId, blueprintId);

    public static List<(EntityId EntityId, IReadOnlyDictionary<LedgerId, UInt128> Composition)> Environments(
        GenesisConfig config)
    {
        var result = new List<(EntityId, IReadOnlyDictionary<LedgerId, UInt128>)>();
        foreach (var (_, envEid, sub) in EntityCompositions.Environments)
        {
            var mass = config.GetEnvironmentMass(sub);
            if (mass == UInt128.Zero)
                continue;
            result.Add((envEid, new Dictionary<LedgerId, UInt128> { [sub] = mass }));
        }

        return result;
    }
}
