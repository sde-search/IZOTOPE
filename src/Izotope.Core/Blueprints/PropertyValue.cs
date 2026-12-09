namespace Izotope.Core.Blueprints;

/// <summary>
/// Вклад свойства: сколько ячеек чертежа заполнено его веществами.
/// Ноль — способности нет. Кванты не создаются.
/// </summary>
public static class PropertyValue
{
    public static int AmountOf(BlueprintGraph graph, GameProperty property)
    {
        if (property.Substances.Count == 0)
            return 0;

        var wanted = property.Substances.Select(s => s.Value).ToHashSet();
        return graph.Nodes.Count(node => wanted.Contains(node.LedgerId) && node.Mass > UInt128.Zero);
    }
}
