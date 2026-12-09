using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Ответ лаборатории чертежей: ячейки, масса по веществам и настоящие ТТХ.
/// Внутренний помощник эндпоинта, публичного API сборки не расширяет.
/// </summary>
internal static class CustomBlueprintPayload
{
    public static object ToPayload(string id, string category, BlueprintGraph graph, PropertyFileStore? store)
    {
        var slotNode = BlueprintGraphRules.ToSlotNode(graph, id);
        var stats = EntityStatsCalculator.Default.Calculate(slotNode);
        return new
        {
            blueprintId = id,
            name = graph.Name.Trim(),
            category,
            resultTemplate = BlueprintGraphRules.TemplateFor(category),
            nodes = graph.Nodes,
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
            propertyScores = PropertyScores(graph, store),
        };
    }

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

    private static IEnumerable<object> PropertyScores(BlueprintGraph graph, PropertyFileStore? store)
    {
        var catalog = store?.Catalog()
            ?? PropertyCatalog.BuiltIn.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;

            var amount = PropertyValue.AmountOf(graph, property);
            var required = property.Substances.Count > 0;
            var satisfied = required && property.Substances.All(substance =>
                graph.Nodes.Any(node => node.LedgerId == substance.Value && node.Mass > UInt128.Zero));

            yield return new
            {
                id = property.Id,
                title = property.Title,
                amount,
                active = !property.IsDraft && amount > 0,
                pending = property.IsDraft,
                required,
                satisfied,
            };
        }
    }
}
