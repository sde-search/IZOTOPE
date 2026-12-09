using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Ответ лаборатории чертежей: ячейки, масса по веществам, доли свойств и настоящие ТТХ.
/// Внутренний помощник эндпоинта, публичного API сборки не расширяет.
/// </summary>
internal static class CustomBlueprintPayload
{
    public static object ToPayload(string id, string category, BlueprintGraph graph, PropertyFileStore? store)
    {
        var catalog = Catalog(store);
        var slotNode = BlueprintGraphRules.ToSlotNode(graph, id);
        var stats = EntityStatsCalculator.Default.Calculate(slotNode);
        return new
        {
            blueprintId = id,
            name = graph.Name.Trim(),
            category,
            resultTemplate = BlueprintGraphRules.TemplateFor(category),
            nodes = graph.Nodes,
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
            propertyScores = PropertyScores(graph, catalog),
        };
    }

    private static IReadOnlyDictionary<string, GameProperty> Catalog(PropertyFileStore? store) =>
        store?.Catalog()
        ?? PropertyCatalog.BuiltIn.ToDictionary(p => p.Id, StringComparer.Ordinal);

    private static IEnumerable<object> Cells(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, GameProperty> catalog) =>
        graph.Nodes.Select(node =>
        {
            var shares = new List<object>();
            foreach (var use in graph.Properties)
            {
                if (!catalog.TryGetValue(use.PropertyId, out var property))
                    continue;

                var share = PropertyValue.CellShare(node, property);
                if (!SubstanceComposition.PassesThreshold(share))
                    continue;

                var usefulMass = PropertyValue.UsefulMassOf(node, property);
                shares.Add(new
                {
                    propertyId = property.Id,
                    title = property.Title,
                    sharePermille = share,
                    usefulMass = usefulMass.ToString(),
                });
            }

            return (object)new
            {
                id = node.Id,
                label = node.Label,
                ledgerId = node.LedgerId,
                mass = node.Mass.ToString(),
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
                mass = group.Aggregate(UInt128.Zero, (total, node) => checked(total + node.Mass)).ToString(),
            });

    private static IEnumerable<object> PropertyScores(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;

            var amount = PropertyValue.AmountOf(graph, property);
            var required = property.Substances.Count > 0;
            var satisfied = PropertyValue.IsSatisfied(graph, property);
            var usefulMass = PropertyValue.UsefulMass(graph, property);
            var cellsMass = PropertyValue.CellsMass(graph, property);

            yield return new
            {
                id = property.Id,
                title = property.Title,
                amount,
                active = !property.IsDraft && amount > 0,
                pending = property.IsDraft,
                required,
                satisfied,
                cells = amount,
                usefulMass = usefulMass.ToString(),
                cellsMass = cellsMass.ToString(),
                efficiencyPermille = PropertyValue.EfficiencyPermille(graph, property),
                substances = property.Substances.Select(substance => new
                {
                    ledgerId = substance.Value,
                    name = SubstanceNames.GetName(substance),
                    sharePermille = BestShare(graph, substance),
                }),
            };
        }
    }

    private static int BestShare(BlueprintGraph graph, LedgerId substance)
    {
        var best = 0;
        foreach (var node in graph.Nodes)
        {
            if (node.Mass == UInt128.Zero)
                continue;
            best = Math.Max(best, SubstanceComposition.SharePermille(new LedgerId(node.LedgerId), substance));
        }

        return best;
    }
}
