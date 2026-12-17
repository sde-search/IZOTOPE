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
        IReadOnlyDictionary<ulong, UInt128>? targetMasses = null)
    {
        var result = new Dictionary<ulong, IReadOnlyDictionary<LedgerId, UInt128>>();
        foreach (var entity in entities)
        {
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
                    result[(ulong)entity.Id] = BlueprintValidator.FlattenTotalMaterials(starter);
                    continue;
                }

                var byId = labCatalog?.Find(entity.BlueprintId);
                if (byId != null)
                {
                    var labComposition = ComposeLab(
                        byId.Graph, mass, entity.TemplateName,
                        (ulong)config.Seed, (ulong)entity.Id, entity.BlueprintId ?? "");
                    result[(ulong)entity.Id] = AddStarterProtium(config, labComposition, entity.TemplateName);
                    continue;
                }
            }

            var labEntry = entity.BlueprintId == null ? null : labCatalog?.Find(entity.BlueprintId);
            if (labEntry != null)
            {
                var labComposition = ComposeLab(
                    labEntry.Graph, mass, entity.TemplateName,
                    (ulong)config.Seed, (ulong)entity.Id, entity.BlueprintId ?? "");
                result[(ulong)entity.Id] = AddStarterProtium(config, labComposition, entity.TemplateName);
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

            result[(ulong)entity.Id] = composition;
        }

        return result;
    }

    private static IReadOnlyDictionary<LedgerId, UInt128> AddStarterProtium(
        GenesisConfig config,
        IReadOnlyDictionary<LedgerId, UInt128> composition,
        string templateName)
    {
        if (templateName is not (EntityTemplates.Ship or EntityTemplates.PlayerShip))
            return composition;
        var starter = UInt128.Parse(config.StarterShipProtium);
        if (starter == UInt128.Zero)
            return composition;
        var copy = new Dictionary<LedgerId, UInt128>(composition);
        copy[SubstanceLedgers.Protium] = copy.GetValueOrDefault(SubstanceLedgers.Protium, UInt128.Zero) + starter;
        return copy;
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
