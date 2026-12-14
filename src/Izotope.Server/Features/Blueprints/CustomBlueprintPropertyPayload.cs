using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Blueprints;

/// <summary>
/// Свойства и каналы лабораторного чертежа: статусы, параметры и оценки механик.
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
        PropertyMechanics? mechanics,
        IReadOnlyDictionary<string, List<GameProperty>> groups,
        ulong seed = 0)
    {
        foreach (var use in graph.Properties)
        {
            if (!catalog.TryGetValue(use.PropertyId, out var property))
                continue;

            var key = PropertyRules.NormalizeKey(property.Reader);
            var group = key.Length > 0 && groups.TryGetValue(key, out var found)
                ? found
                : [property];
            var channel = key.Length > 0
                ? PropertyValue.ChannelOf(graph, key, group)
                : PropertyChannel.Empty;
            var mechanic = mechanics?.Find(key);
            var hasMechanic = mechanic != null;
            var covered = channel.CellsMass > UInt128.Zero;
            var satisfied = PropertyValue.IsSatisfied(graph, property);
            var active = hasMechanic && satisfied && covered;
            var pending = key.Length > 0 && !hasMechanic;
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
                reader = key,
                description = property.Description,
                parameters = property.Parameters,
                mechanic = mechanic == null ? null : new
                {
                    key = mechanic.Key,
                    title = mechanic.Title,
                    description = mechanic.Description,
                    parameters = DescribeParameters(mechanic.Parameters),
                },
                hasMechanic,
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
        PropertyMechanics? mechanics,
        IReadOnlyDictionary<string, List<GameProperty>> groups,
        ulong seed = 0)
    {
        foreach (var (key, properties) in groups.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var channel = PropertyValue.ChannelOf(graph, key, properties);
            var mechanic = mechanics?.Find(key);
            var result = mechanic?.Evaluate(Context(graph, key, properties, properties[0].Parameters, seed));
            yield return new
            {
                key,
                title = mechanic?.Title,
                description = mechanic?.Description,
                hasMechanic = mechanic != null,
                covered = channel.CellsMass > UInt128.Zero,
                usefulMass = channel.UsefulMass.ToString(),
                cellsMass = channel.CellsMass.ToString(),
                efficiencyPermille = channel.EfficiencyPermille,
                kind = result == null ? null : result.Value.Kind == MechanicResultKind.Flag ? "flag" : "number",
                value = result?.Value,
                unit = result?.Unit,
            };
        }
    }

    private static MechanicContext Context(
        BlueprintGraph graph,
        string key,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyDictionary<string, string> parameters,
        ulong seed) => new()
        {
            Cells = PropertyValue.ChannelCells(graph, key, properties),
            TotalMass = PropertyValue.TotalMass(graph),
            Properties = properties,
            Parameters = parameters,
            Traits = MaterialTraitRegistry.Default,
            Channel = PropertyValue.ChannelOf(graph, key, properties),
            Randomizer = Izotope.Core.Mechanics.Randomizer.Default,
            Seed = seed,
        };

    private static IEnumerable<object> DescribeParameters(IReadOnlyList<MechanicParameter> parameters) =>
        parameters.Select(parameter => new
        {
            name = parameter.Name,
            title = parameter.Title,
            kind = parameter.Kind switch
            {
                MechanicParameterKind.Number => "number",
                MechanicParameterKind.Select => "select",
                MechanicParameterKind.Ledger => "ledger",
                _ => "text",
            },
            defaultValue = parameter.DefaultValue,
            description = parameter.Description,
            unit = parameter.Unit,
            options = parameter.Options,
            optionLabels = parameter.OptionLabels,
        });

    private static int BestShare(BlueprintGraph graph, LedgerId substance)
    {
        var best = 0;
        foreach (var node in graph.Nodes)
        {
            if (node.Mass == UInt128.Zero)
                continue;
            best = Math.Max(best, SubstanceComposition.FeedSharePermille(new LedgerId(node.LedgerId), substance));
        }

        return best;
    }
}
