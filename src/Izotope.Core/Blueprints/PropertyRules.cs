namespace Izotope.Core.Blueprints;

/// <summary>Проверки черновика и подключения свойства к чертежу.</summary>
public static class PropertyRules
{
    public static IReadOnlyList<string> ValidateDraft(string title, IReadOnlyList<PropertyAxisRule> axes)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 80)
            errors.Add("Название свойства: от 1 до 80 символов.");
        if (axes.Count == 0)
            errors.Add("Выберите хотя бы одну ось.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var axis in axes)
        {
            if (!PropertyCatalog.KnownAxis(axis.Axis))
                errors.Add($"Неизвестная ось {axis.Axis}.");
            if (!seen.Add(axis.Axis))
                errors.Add($"Ось {axis.Axis} указана дважды.");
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

        if (graph.Nodes.Any(n => !string.IsNullOrEmpty(n.Role) && !IsRoleToken(n.Role)))
            errors.Add("Роль слота: латиница, цифры и подчёркивание, до 32 знаков.");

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

            errors.AddRange(ValidateWeights(property, use.Weights));
            if (use.NodeIds.Count > 0)
            {
                if (use.NodeIds.Any(id => graph.Nodes.All(n => n.Id != id)))
                    errors.Add($"«{property.Title}» ссылается на отсутствующую ячейку.");
            }
            else if (property.ReadRoles.Count > 0
                && !graph.Nodes.Any(n => property.ReadRoles.Contains(n.Role)))
            {
                errors.Add($"Для «{property.Title}» нужен слот с ролью: {string.Join(", ", property.ReadRoles)}.");
            }
            else if (property.ReadRoles.Count == 0)
                errors.Add($"Отметьте ячейки, которые кормят «{property.Title}».");
        }

        return errors;
    }

    public static IReadOnlyList<string> ValidateWeights(GameProperty property, IReadOnlyList<PropertyWeight> weights)
    {
        var errors = new List<string>();
        var allowed = property.Axes.Select(a => a.Axis).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sum = 0;
        foreach (var weight in weights)
        {
            if (!allowed.Contains(weight.Axis))
                errors.Add($"Ось {weight.Axis} не входит в «{property.Title}».");
            if (!seen.Add(weight.Axis))
                errors.Add($"Вес оси {weight.Axis} указан дважды.");
            if (weight.Weight is < 0 or > 1000)
                errors.Add($"Вес оси {weight.Axis}: от 0 до 1000.");
            sum += weight.Weight;
        }

        if (seen.Count != allowed.Count || sum != 1000)
            errors.Add($"Веса «{property.Title}» в сумме дают 1000 и покрывают все её оси.");
        return errors;
    }

    public static bool KnownMode(string? mode) =>
        mode is "ratio" or "threshold" or "capacity";

    public static bool IsRoleToken(string role) =>
        role.Length is >= 1 and <= 32
        && role.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
}
