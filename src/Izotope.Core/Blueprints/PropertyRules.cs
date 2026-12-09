using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>Проверки черновика и подключения свойства к чертежу.</summary>
public static class PropertyRules
{
    public static IReadOnlyList<string> ValidateDraft(string title, IReadOnlyList<LedgerId> substances)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 80)
            errors.Add("Название свойства: от 1 до 80 символов.");
        if (substances.Count == 0)
            errors.Add("Выберите хотя бы одно вещество.");

        var seen = new HashSet<uint>();
        foreach (var substance in substances)
        {
            if (!SubstanceLedgers.AllSubstances.Contains(substance))
                errors.Add($"Неизвестное вещество LedgerId {substance.Value}.");
            if (!seen.Add(substance.Value))
                errors.Add($"Вещество «{NameOf(substance)}» указано дважды.");
        }

        return errors;
    }

    public static IReadOnlyList<string> ValidateUses(
        BlueprintGraph graph,
        IReadOnlyList<BlueprintPropertyUse> uses,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var errors = new List<string>();
        if (uses.Count == 0)
            return errors;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var use in uses)
        {
            if (!ids.Add(use.PropertyId))
                errors.Add($"Свойство {use.PropertyId} подключено дважды.");
            if (!catalog.TryGetValue(use.PropertyId, out var property))
            {
                errors.Add($"Свойство {use.PropertyId} не найдено.");
                continue;
            }

            if (property.Substances.Count == 0)
            {
                errors.Add($"У свойства «{property.Title}» не выбраны вещества.");
                continue;
            }

            foreach (var substance in property.Substances)
            {
                var filled = graph.Nodes.Any(node =>
                    node.Mass > UInt128.Zero
                    && SubstanceComposition.Contains(new LedgerId(node.LedgerId), substance));
                if (!filled)
                    errors.Add($"В чертеже нет ячейки, содержащей вещество «{NameOf(substance)}» (минимум 1%).");
            }
        }

        return errors;
    }

    private static string NameOf(LedgerId id) =>
        SubstanceLedgers.AllSubstances.Contains(id)
            ? SubstanceNames.GetName(id)
            : $"LedgerId {id.Value}";
}
