using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Чистый валидатор и агрегатор рекурсивного дерева слотов (SlotNode).
/// Проверяет обязательные слоты, типы категорий, разрешённые вещества, диапазоны масс
/// и глубину вложенности (<= MaxDepth).
/// </summary>
public static class BlueprintValidator
{
    public const int MaxDepth = 4;

    public static BlueprintValidationResult Validate(SlotNode root, BlueprintRegistry registry)
    {
        var errors = new List<string>();
        ValidateNode(root, registry, depth: 0, path: "root", errors);
        return new BlueprintValidationResult(errors);
    }

    /// <summary>
    /// Рекурсивно суммирует все кванты материалов по LedgerId во всём дереве слотов.
    /// Используется для строгой сверки с балансами TigerBeetle.
    /// </summary>
    public static Dictionary<LedgerId, UInt128> FlattenTotalMaterials(SlotNode root)
    {
        var totals = new Dictionary<LedgerId, UInt128>();
        Accumulate(root, depth: 0, totals);
        return totals;
    }

    private static void Accumulate(SlotNode node, int depth, Dictionary<LedgerId, UInt128> totals)
    {
        if (depth > MaxDepth) return;

        foreach (var fill in node.Materials.Values)
        {
            if (fill.Mass > UInt128.Zero)
                totals[fill.LedgerId] = totals.GetValueOrDefault(fill.LedgerId, UInt128.Zero) + fill.Mass;
        }

        foreach (var child in node.Children.Values)
            Accumulate(child, depth + 1, totals);
    }

    private static void ValidateNode(
        SlotNode node, BlueprintRegistry registry, int depth, string path, List<string> errors)
    {
        if (depth > MaxDepth)
        {
            errors.Add($"{path}: превышена максимальная глубина вложенности слотов ({MaxDepth}).");
            return;
        }

        var def = registry.Get(node.BlueprintId);
        if (def == null)
        {
            errors.Add($"{path}: неизвестный чертёж '{node.BlueprintId}'.");
            return;
        }

        var knownSlots = new Dictionary<string, BlueprintSlotDef>(StringComparer.Ordinal);
        foreach (var slot in def.Slots)
            knownSlots[slot.SlotId] = slot;

        foreach (var matSlotId in node.Materials.Keys)
        {
            if (!knownSlots.TryGetValue(matSlotId, out var sd) || sd.Kind != SlotKind.Material)
                errors.Add($"{path}.{matSlotId}: слот не является материальным в чертеже '{def.BlueprintId}'.");
        }

        foreach (var childSlotId in node.Children.Keys)
        {
            if (!knownSlots.TryGetValue(childSlotId, out var sd) || sd.Kind != SlotKind.Module)
                errors.Add($"{path}.{childSlotId}: слот не является модульным в чертеже '{def.BlueprintId}'.");
        }

        foreach (var slot in def.Slots)
        {
            var slotPath = $"{path}.{slot.SlotId}";
            if (slot.Kind == SlotKind.Material)
            {
                if (!node.Materials.TryGetValue(slot.SlotId, out var fill) || fill.Mass == UInt128.Zero)
                {
                    if (slot.Required)
                        errors.Add($"{slotPath}: обязательный материальный слот не заполнен.");
                    continue;
                }

                if (slot.AllowedLedgers.Count > 0 && !slot.AllowedLedgers.Contains(fill.LedgerId))
                    errors.Add($"{slotPath}: вещество {fill.LedgerId.Value} не разрешено для слота.");

                if (fill.Mass < slot.MinMass || fill.Mass > slot.MaxMass)
                    errors.Add($"{slotPath}: масса {fill.Mass} вне диапазона [{slot.MinMass}..{slot.MaxMass}].");
            }
            else
            {
                if (!node.Children.TryGetValue(slot.SlotId, out var child))
                {
                    if (slot.Required)
                        errors.Add($"{slotPath}: обязательный модульный слот не заполнен.");
                    continue;
                }

                var childDef = registry.Get(child.BlueprintId);
                if (childDef == null)
                {
                    errors.Add($"{slotPath}: неизвестный дочерний чертёж '{child.BlueprintId}'.");
                    continue;
                }

                if (!string.IsNullOrEmpty(slot.AcceptsCategory)
                    && !string.Equals(childDef.Category, slot.AcceptsCategory, StringComparison.Ordinal))
                {
                    errors.Add($"{slotPath}: ожидалась категория '{slot.AcceptsCategory}', получен '{childDef.Category}'.");
                    continue;
                }

                ValidateNode(child, registry, depth + 1, slotPath, errors);
            }
        }
    }
}
