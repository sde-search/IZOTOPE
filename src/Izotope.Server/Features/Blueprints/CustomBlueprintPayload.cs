using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Ответ лаборатории чертежей: ячейки, масса по веществам, каналы свойств и ТТХ.
/// Внутренний помощник эндпоинта, публичного API сборки не расширяет.
/// </summary>
internal static class CustomBlueprintPayload
{
    public static object ToPayload(
        string id,
        string category,
        BlueprintGraph graph,
        PropertyFileStore? store,
        PropertyMechanics? mechanics)
    {
        var catalog = Catalog(store);
        var groups = CustomBlueprintPropertyPayload.GroupByKey(graph, catalog);
        var seed = (ulong)Izotope.Core.Mechanics.RandomSeed.FromText(id);
        var slotNode = BlueprintGraphRules.ToSlotNode(graph, id);
        var stats = EntityStatsCalculator.Default.Calculate(slotNode);
        return new
        {
            blueprintId = id,
            name = graph.Name.Trim(),
            category,
            resultTemplate = BlueprintGraphRules.TemplateFor(category),
            nodes = graph.Nodes,
            roles = graph.Roles,
            cells = Cells(graph, catalog),
            properties = graph.Properties,
            totalMass = stats.TotalMass.ToString(),
            byLedger = ByLedger(graph),
            roleStatsAvailable = false,
            notes = new[]
            {
                "Скорость, бак и сканер считаются по ролям слотов (двигатель/бак/сканер); плоские ячейки их пока не задают.",
                "Масса, щит и жизнеобеспечение считаются из состава и масс ячеек.",
            },
            stats = EntityComputedStatsDto.From(stats),
            propertyScores = CustomBlueprintPropertyPayload.PropertyScores(graph, catalog, mechanics, groups, seed),
            channels = CustomBlueprintPropertyPayload.Channels(graph, mechanics, groups, seed),
        };
    }

    private static IReadOnlyDictionary<string, GameProperty> Catalog(PropertyFileStore? store) =>
        store?.Catalog()
        ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);

    private static IEnumerable<object> Cells(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, GameProperty> catalog) =>
        graph.Nodes.Select(node =>
        {
            var sampleLedgerId = BlueprintGraphRules.ResolveLedgerId(
                node,
                RandomSeed.FromText(graph.Name, (ulong)node.Id, 1UL));
            var sampleNode = sampleLedgerId == node.LedgerId
                ? node
                : new BlueprintGraphNode
                {
                    Id = node.Id,
                    Label = node.Label,
                    LedgerId = sampleLedgerId,
                    Mass = node.Mass,
                    RandomMass = node.RandomMass,
                    RandomSubstance = node.RandomSubstance,
                };

            var shares = new List<object>();
            foreach (var use in graph.Properties)
            {
                if (!catalog.TryGetValue(use.PropertyId, out var property))
                    continue;

                var share = PropertyValue.CellShare(sampleNode, property);
                if (!SubstanceComposition.PassesThreshold(share))
                    continue;

                var usefulMass = PropertyValue.UsefulMassOf(sampleNode, property);
                shares.Add(new
                {
                    propertyId = property.Id,
                    title = property.Title,
                    sharePermille = share,
                    usefulMass = usefulMass.ToString(),
                });
            }

            var sample = node.Mass > UInt128.Zero
                ? node.Mass
                : node.RandomMass == null
                    ? UInt128.Zero
                    : Randomizer.Roll(
                        node.RandomMass,
                        RandomSeed.FromText(graph.Name, (ulong)node.Id));
            return (object)new
            {
                id = node.Id,
                label = node.Label,
                ledgerId = node.LedgerId,
                mass = node.Mass.ToString(),
                randomMass = node.RandomMass,
                randomSubstance = node.RandomSubstance,
                sampleLedgerId,
                sampleSubstanceName = SubstanceNames.GetName(new LedgerId(sampleLedgerId)),
                sampleTier = SubstanceLedgers.GetTier(new LedgerId(sampleLedgerId)),
                sampleMass = sample.ToString(),
                shares,
            };
        });

    private static IEnumerable<object> ByLedger(BlueprintGraph graph) =>
        graph.Nodes
            .GroupBy(node => node.LedgerId)
            .OrderBy(group => group.Key)
            .Select(group => new
            {
                ledgerId = group.Key,
                name = SubstanceNames.GetName(new LedgerId(group.Key)),
                mass = group.Aggregate(UInt128.Zero, (total, node) => checked(total + EffectiveMass(graph, node))).ToString(),
            });

    private static UInt128 EffectiveMass(BlueprintGraph graph, BlueprintGraphNode node) =>
        node.Mass > UInt128.Zero || node.RandomMass == null
            ? node.Mass
            : Randomizer.Roll(node.RandomMass, RandomSeed.FromText(graph.Name, (ulong)node.Id));
}
