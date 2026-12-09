using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Свойства и каналы лабораторного чертежа: статусы свойств и оценки механик.
/// Вынесено из <see cref="CustomBlueprintPayload"/>, чтобы держать файлы короткими.
/// </summary>
internal static class CustomBlueprintPropertyPayload
{
    public static Dictionary<string, List<GameProperty>> GroupByKey(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var groups = new Dictionary<string, List<GameProperty>>(StringComparer.Ordinal);
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;
            var key = PropertyRules.NormalizeKey(property.Reader);
            if (key.Length == 0)
                continue;
            if (!groups.TryGetValue(key, out var group))
            {
                group = [];
                groups[key] = group;
            }

            group.Add(property);
        }

        return groups;
    }

    public static IEnumerable<object> PropertyScores(
        BlueprintGraph graph,
        IReadOnlyDictionary<string, GameProperty> catalog,
        PropertyConsumers? consumers,
        IReadOnlyDictionary<string, List<GameProperty>> groups)
    {
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;

            var key = PropertyRules.NormalizeKey(property.Reader);
            var channel = key.Length > 0 && groups.TryGetValue(key, out var group)
                ? PropertyValue.ChannelOf(graph, key, group)
                : PropertyChannel.Empty;
            var consumer = consumers?.Find(key);
            var hasConsumer = consumer != null;
            var covered = channel.CellsMass > UInt128.Zero;
            var satisfied = PropertyValue.IsSatisfied(graph, property);
            var active = hasConsumer && satisfied && covered;
            var pending = key.Length > 0 && !hasConsumer;
            var draft = key.Length == 0;

            var amount = PropertyValue.AmountOf(graph, property);
            var usefulMass = PropertyValue.UsefulMass(graph, property);
            var cellsMass = PropertyValue.CellsMass(graph, property);

            yield return new
            {
                id = property.Id,
                title = property.Title,
                amount,
                active,
                pending,
                draft,
                covered,
                status = draft ? "draft" : pending ? "pending" : active ? "active" : "uncovered",
                required = property.Substances.Count > 0,
                satisfied,
                cells = amount,
                usefulMass = usefulMass.ToString(),
                cellsMass = cellsMass.ToString(),
                efficiencyPermille = PropertyValue.EfficiencyPermille(graph, property),
                consumer = consumer == null ? null : new
                {
                    key = consumer.Key,
                    title = consumer.Title,
                    description = consumer.Description,
                },
                hasConsumer,
                substances = property.Substances.Select(substance => new
                {
                    ledgerId = substance.Value,
                    name = SubstanceNames.GetName(substance),
                    sharePermille = BestShare(graph, substance),
                }),
            };
        }
    }

    public static IEnumerable<object> Channels(
        BlueprintGraph graph,
        PropertyConsumers? consumers,
        IReadOnlyDictionary<string, List<GameProperty>> groups)
    {
        foreach (var (key, properties) in groups.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var channel = PropertyValue.ChannelOf(graph, key, properties);
            var consumer = consumers?.Find(key);
            yield return new
            {
                key,
                title = consumer?.Title,
                description = consumer?.Description,
                hasConsumer = consumer != null,
                covered = channel.CellsMass > UInt128.Zero,
                usefulMass = channel.UsefulMass.ToString(),
                cellsMass = channel.CellsMass.ToString(),
                efficiencyPermille = channel.EfficiencyPermille,
                value = consumer?.Evaluate(channel),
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
