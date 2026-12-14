using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Вклад свойства: ячейки, которые содержат его вещества (доля не меньше 1%).
/// Полезная часть идёт в свойство, остальная масса ячейки — балласт.
/// </summary>
public static class PropertyValue
{
    /// <summary>Число ячеек, которые кормят свойство.</summary>
    public static int AmountOf(BlueprintGraph graph, GameProperty property) =>
        FedCells(graph, property).Count();

    /// <summary>Полезная масса: Σ масса × доля / 1000. Остаток от деления остаётся балластом.</summary>
    public static UInt128 UsefulMass(BlueprintGraph graph, GameProperty property)
    {
        var total = UInt128.Zero;
        foreach (var (node, _) in FedCells(graph, property))
            total += UsefulMassOf(node, property);
        return total;
    }

    /// <summary>
    /// Полезная масса одной ячейки: масса × лучшая доля / 1000.
    /// Умножение проверяется на переполнение; для валидных графов (≤ MaxCellMass) его нет.
    /// </summary>
    public static UInt128 UsefulMassOf(BlueprintGraphNode node, GameProperty property)
    {
        var share = CellShare(node, property);
        if (!SubstanceComposition.PassesThreshold(share))
            return UInt128.Zero;

        return UsefulFromShare(node.Mass, share);
    }

    /// <summary>
    /// Канал по ключу: объединение ячеек всех свойств с этим ключом.
    /// На ячейку берётся максимум доли по веществам всех свойств — без двойного счёта.
    /// </summary>
    public static PropertyChannel ChannelOf(
        BlueprintGraph graph,
        string key,
        IEnumerable<GameProperty> properties)
    {
        var substances = ChannelSubstances(properties, key);
        if (substances.Count == 0)
            return PropertyChannel.Empty;

        var useful = UInt128.Zero;
        var cellsMass = UInt128.Zero;
        foreach (var (node, share) in FedChannelCells(graph, substances))
        {
            cellsMass += node.Mass;
            useful += UsefulFromShare(node.Mass, share);
        }

        if (cellsMass == UInt128.Zero)
            return PropertyChannel.Empty;

        var weighted = MultiplyOrThrow(useful, (UInt128)SubstanceComposition.ShareScale);
        return new PropertyChannel(useful, cellsMass, (int)(weighted / cellsMass));
    }

    /// <summary>Ячейки, которые кормят канал: вещество и полная масса ячейки.</summary>
    public static IReadOnlyList<MaterialFill> ChannelCells(
        BlueprintGraph graph,
        string key,
        IEnumerable<GameProperty> properties)
    {
        var substances = ChannelSubstances(properties, key);
        var cells = new List<MaterialFill>();
        foreach (var (node, _) in FedChannelCells(graph, substances))
            cells.Add(new MaterialFill(new LedgerId(node.LedgerId), node.Mass));
        return cells;
    }

    /// <summary>Общая масса всех ячеек чертежа.</summary>
    public static UInt128 TotalMass(BlueprintGraph graph)
    {
        var total = UInt128.Zero;
        foreach (var node in graph.Nodes)
            total += node.Mass;
        return total;
    }

    /// <summary>Суммарная масса ячеек, которые кормят свойство (полезная часть + балласт).</summary>
    public static UInt128 CellsMass(BlueprintGraph graph, GameProperty property)
    {
        var total = UInt128.Zero;
        foreach (var (node, _) in FedCells(graph, property))
            total += node.Mass;
        return total;
    }

    /// <summary>Доля полезной массы в массе кормящих ячеек, в промилле. Ноль при пустом наборе.</summary>
    public static int EfficiencyPermille(BlueprintGraph graph, GameProperty property)
    {
        var cellsMass = CellsMass(graph, property);
        if (cellsMass == UInt128.Zero)
            return 0;

        var useful = UsefulMass(graph, property);
        var weighted = MultiplyOrThrow(useful, (UInt128)SubstanceComposition.ShareScale);
        return (int)(weighted / cellsMass);
    }

    /// <summary>Все вещества свойства содержатся хотя бы в одной заполненной ячейке.</summary>
    public static bool IsSatisfied(BlueprintGraph graph, GameProperty property)
    {
        if (property.Substances.Count == 0)
            return false;

        return property.Substances.All(substance => graph.Nodes.Any(node =>
            node.Mass > UInt128.Zero
            && SubstanceComposition.Feeds(new LedgerId(node.LedgerId), substance)));
    }

    /// <summary>Лучшая доля ячейки по веществам свойства, в промилле.</summary>
    public static int CellShare(BlueprintGraphNode node, GameProperty property)
    {
        var ledger = new LedgerId(node.LedgerId);
        var best = 0;
        foreach (var substance in property.Substances)
            best = Math.Max(best, SubstanceComposition.FeedSharePermille(ledger, substance));
        return best;
    }

    private static IEnumerable<(BlueprintGraphNode Node, int Share)> FedCells(
        BlueprintGraph graph,
        GameProperty property)
    {
        if (property.Substances.Count == 0)
            yield break;

        foreach (var node in graph.Nodes)
        {
            if (node.Mass == UInt128.Zero)
                continue;

            var share = CellShare(node, property);
            if (SubstanceComposition.PassesThreshold(share))
                yield return (node, share);
        }
    }

    private static List<LedgerId> ChannelSubstances(IEnumerable<GameProperty> properties, string key)
    {
        var normalized = PropertyRules.NormalizeKey(key);
        if (normalized.Length == 0)
            return [];

        return properties
            .Where(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader), normalized, StringComparison.Ordinal))
            .SelectMany(property => property.Substances)
            .Distinct()
            .ToList();
    }

    private static IEnumerable<(BlueprintGraphNode Node, int Share)> FedChannelCells(
        BlueprintGraph graph,
        IReadOnlyList<LedgerId> substances)
    {
        foreach (var node in graph.Nodes)
        {
            if (node.Mass == UInt128.Zero)
                continue;

            var ledger = new LedgerId(node.LedgerId);
            var share = 0;
            foreach (var substance in substances)
                share = Math.Max(share, SubstanceComposition.FeedSharePermille(ledger, substance));

            if (SubstanceComposition.PassesThreshold(share))
                yield return (node, share);
        }
    }

    /// <summary>Умножение с явной проверкой: валидные графы (≤ MaxCellMass) не переполняются.</summary>
    private static UInt128 MultiplyOrThrow(UInt128 left, UInt128 right)
    {
        if (left != UInt128.Zero && right > UInt128.MaxValue / left)
            throw new OverflowException("Переполнение при расчёте массы свойства.");

        return left * right;
    }

    private static UInt128 UsefulFromShare(UInt128 mass, int share)
    {
        if (!SubstanceComposition.PassesThreshold(share))
            return UInt128.Zero;

        var weighted = MultiplyOrThrow(mass, (UInt128)share);
        return weighted / (UInt128)SubstanceComposition.ShareScale;
    }
}
