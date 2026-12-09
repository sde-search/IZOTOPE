using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>Проверки свойства-канала и его подключения к чертежу.</summary>
public static class PropertyRules
{
    public const int MaxKeyLength = 40;

    public static IReadOnlyList<string> ValidateDraft(
        string title,
        IReadOnlyList<LedgerId> substances,
        string? reader)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 80)
            errors.Add("Название свойства: от 1 до 80 символов.");
        if (substances.Count == 0)
            errors.Add("Выберите хотя бы одно вещество.");

        var key = NormalizeKey(reader);
        if (key.Length > 0 && !IsValidKey(key))
            errors.Add("Ключ потребителя: только a-z, 0-9, _, ., - (до 40 символов).");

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

    /// <summary>Ключ к нижнему регистру и без внешних пробелов: " Speed " → "speed".</summary>
    public static string NormalizeKey(string? reader) => (reader ?? "").Trim().ToLowerInvariant();

    /// <summary>Ключ либо пуст, либо `[a-z0-9_.-]{1,40}`; кириллица и пробелы запрещены.</summary>
    public static bool IsValidKey(string key)
    {
        if (key.Length is < 1 or > MaxKeyLength)
            return false;

        foreach (var ch in key)
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.' or '-')
                continue;
            return false;
        }

        return true;
    }

    private static string NameOf(LedgerId id) =>
        SubstanceLedgers.AllSubstances.Contains(id)
            ? SubstanceNames.GetName(id)
            : $"LedgerId {id.Value}";
}
