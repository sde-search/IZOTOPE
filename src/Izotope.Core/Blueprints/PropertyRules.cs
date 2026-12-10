using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>Проверки свойства-канала и его подключения к чертежу.</summary>
public static class PropertyRules
{
    public const int MaxKeyLength = 40;

    public static IReadOnlyList<string> ValidateDraft(
        string title,
        IReadOnlyList<LedgerId> substances,
        string? reader,
        IReadOnlyDictionary<string, string>? parameters = null,
        IReadOnlyList<MechanicParameter>? schema = null,
        string? description = null)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 80)
            errors.Add("Название свойства: от 1 до 80 символов.");
        if (substances.Count == 0)
            errors.Add("Выберите хотя бы одно вещество.");
        if ((description ?? "").Length > 1000)
            errors.Add("Описание механики: не больше 1000 символов.");

        var key = NormalizeKey(reader);
        if (key.Length > 0 && !IsValidKey(key))
            errors.Add("Ключ потребителя: только a-z, 0-9, _, ., - (до 40 символов).");

        errors.AddRange(ValidateParameters(parameters, schema));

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

    /// <summary>Значения параметров обрезаются по краям; имена остаются как есть для валидации.</summary>
    public static IReadOnlyDictionary<string, string> NormalizeParameters(
        IReadOnlyDictionary<string, string>? parameters)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in parameters ?? new Dictionary<string, string>())
            result[name] = (value ?? "").Trim();
        return result;
    }

    /// <summary>
    /// Параметры с подставленными дефолтами схемы. Два свойства канала считаются
    /// одинаковыми, если у них совпадают эффективные значения, а не только запись.
    /// </summary>
    public static IReadOnlyDictionary<string, string> EffectiveParameters(
        IReadOnlyDictionary<string, string>? parameters,
        IReadOnlyList<MechanicParameter>? schema)
    {
        var normalized = NormalizeParameters(parameters);
        if (schema == null || schema.Count == 0)
            return normalized;

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parameter in schema)
        {
            result[parameter.Name] = normalized.TryGetValue(parameter.Name, out var value)
                && !string.IsNullOrWhiteSpace(value)
                ? value.Trim()
                : parameter.DefaultValue;
        }

        foreach (var (name, value) in normalized)
        {
            if (!result.ContainsKey(name))
                result[name] = value;
        }

        return result;
    }

    /// <summary>
    /// Все свойства одного канала обязаны иметь одинаковые эффективные параметры.
    /// Иначе канал зависел бы от порядка свойств.
    /// </summary>
    public static IReadOnlyList<string> ValidateChannelParameters(
        IEnumerable<GameProperty> properties,
        Func<string, IReadOnlyList<MechanicParameter>?> schemaFor)
    {
        var errors = new List<string>();
        var groups = new Dictionary<string, List<GameProperty>>(StringComparer.Ordinal);
        foreach (var property in properties)
        {
            var key = NormalizeKey(property.Reader);
            if (key.Length == 0)
                continue;
            if (!groups.TryGetValue(key, out var group))
            {
                group = [];
                groups[key] = group;
            }

            group.Add(property);
        }

        foreach (var (key, group) in groups)
        {
            if (group.Count < 2)
                continue;

            var schema = schemaFor(key);
            var first = EffectiveParameters(group[0].Parameters, schema);
            if (group.Skip(1).Any(property => !Same(first, EffectiveParameters(property.Parameters, schema))))
                errors.Add($"У свойств канала {key} разные параметры.");
        }

        return errors;
    }

    private static bool Same(
        IReadOnlyDictionary<string, string> left,
        IReadOnlyDictionary<string, string> right)
    {
        if (left.Count != right.Count)
            return false;
        foreach (var (name, value) in left)
        {
            if (!right.TryGetValue(name, out var other) || !string.Equals(value, other, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <summary>Имена параметров `[a-z0-9_]{1,32}`, значения до 64 символов; схема механики дополнительно проверяет типы.</summary>
    public static IReadOnlyList<string> ValidateParameters(
        IReadOnlyDictionary<string, string>? parameters,
        IReadOnlyList<MechanicParameter>? schema = null)
    {
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in parameters ?? new Dictionary<string, string>())
        {
            if (!IsValidParameterName(name))
                errors.Add($"Имя параметра «{name}»: только a-z, 0-9, _ (до 32 символов).");
            if (!seen.Add(name))
                errors.Add($"Параметр «{name}» указан дважды.");
            if ((value ?? "").Length > 64)
                errors.Add($"Значение параметра «{name}»: не больше 64 символов.");
        }

        if (schema != null)
        {
            var known = schema.ToDictionary(p => p.Name, StringComparer.Ordinal);
            foreach (var (name, value) in parameters ?? new Dictionary<string, string>())
            {
                if (!known.TryGetValue(name, out var definition))
                {
                    errors.Add($"Механика не знает параметр «{name}».");
                    continue;
                }

                if (definition.Kind == MechanicParameterKind.Number
                    && !string.IsNullOrWhiteSpace(value)
                    && !long.TryParse(value.Trim(), out _)
                    && !RandomParameter.TryParse(value, out _))
                {
                    errors.Add($"Параметр «{definition.Title}»: нужно целое число или корректный RandomSpec.");
                }

                if (definition.Kind == MechanicParameterKind.Select
                    && !string.IsNullOrWhiteSpace(value)
                    && !definition.Options.Contains(value.Trim(), StringComparer.Ordinal))
                {
                    errors.Add($"Параметр «{definition.Title}»: допустимые значения — {string.Join(", ", definition.Options)}.");
                }

                if (definition.Kind == MechanicParameterKind.Ledger
                    && !string.IsNullOrWhiteSpace(value)
                    && (!uint.TryParse(value.Trim(), out var ledgerId)
                        || !SubstanceLedgers.AllSubstances.Any(substance => substance.Value == ledgerId)))
                {
                    errors.Add($"Параметр «{definition.Title}»: нужно LedgerId вещества из реестра.");
                }
            }
        }

        return errors;
    }

    public static bool IsValidParameterName(string name)
    {
        if (name.Length is < 1 or > 32)
            return false;

        foreach (var ch in name)
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')
                continue;
            return false;
        }

        return true;
    }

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
