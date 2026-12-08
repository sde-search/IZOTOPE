using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Проверка графа лаборатории и проекция в игровой чертёж без ограничения массы.
/// </summary>
public static class BlueprintGraphRules
{
    public const int MaxNodes = 48;

    public static readonly string[] Categories =
    [
        "Ship", "Hull", "Engine", "Scanner", "Tank", "LifeSupport", "Utility", "Custom",
        "Star", "Planet",
    ];

    private static readonly HashSet<string> Corners = new(StringComparer.Ordinal) { "tl", "tr", "bl", "br" };
    private static readonly HashSet<uint> KnownLedgers = SubstanceLedgers.AllSubstances.Select(s => s.Value).ToHashSet();

    public static string TemplateFor(string category) => category switch
    {
        "Ship" => EntityTemplates.PlayerShip,
        "Star" => EntityTemplates.Star,
        "Planet" => EntityTemplates.RockyPlanet,
        _ => "ShipModule",
    };

    public static IReadOnlyList<string> Validate(BlueprintGraph graph, string category)
    {
        var errors = new List<string>();
        var name = graph.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 80)
            errors.Add("Название чертежа: от 1 до 80 символов.");

        if (!Categories.Contains(category))
            errors.Add("Неизвестная категория чертежа.");

        if (graph.Nodes.Count is < 1 or > MaxNodes)
            errors.Add($"В чертеже от 1 до {MaxNodes} слотов.");

        var ids = new HashSet<int>();
        foreach (var node in graph.Nodes)
        {
            if (!ids.Add(node.Id))
                errors.Add($"Слот #{node.Id} повторяется.");
            if (string.IsNullOrWhiteSpace(node.Label) || node.Label.Trim().Length > 40)
                errors.Add($"Метка слота #{node.Id}: от 1 до 40 символов.");
            if (!KnownLedgers.Contains(node.LedgerId))
                errors.Add($"Слот #{node.Id}: вещество {node.LedgerId} не из реестра 58.");
            if (node.X is < -20_000 or > 20_000 || node.Y is < -20_000 or > 20_000)
                errors.Add($"Слот #{node.Id} слишком далеко от холста.");
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in graph.Links)
        {
            if (!ids.Contains(link.FromNode) || !ids.Contains(link.ToNode))
                errors.Add("Связь указывает на отсутствующий слот.");
            if (link.FromNode == link.ToNode)
                errors.Add("Слот нельзя соединить с самим собой.");
            if (!Corners.Contains(link.FromCorner) || !Corners.Contains(link.ToCorner))
                errors.Add("У связи неизвестный угол.");
            if (!used.Add($"{link.FromNode}:{link.FromCorner}") || !used.Add($"{link.ToNode}:{link.ToCorner}"))
                errors.Add("Один угол слота может держать только одну связь.");
        }

        return errors;
    }

    public static BlueprintDefinition ToDefinition(string blueprintId, string category, BlueprintGraph graph)
    {
        var slots = graph.Nodes
            .OrderBy(n => n.Id)
            .Select(n => new BlueprintSlotDef
            {
                SlotId = "n" + n.Id,
                Kind = SlotKind.Material,
                Required = true,
                AllowedLedgers = [new LedgerId(n.LedgerId)],
                MinMass = UInt128.Zero,
                MaxMass = UInt128.MaxValue,
            })
            .ToList();

        return new BlueprintDefinition
        {
            BlueprintId = blueprintId,
            Category = category,
            ResultTemplate = TemplateFor(category),
            Slots = slots,
        };
    }

    public static BlueprintTraitSum FromMaterialSlots(BlueprintDefinition definition, MaterialTraitRegistry traits)
    {
        long density = 0, conductivity = 0, thermal = 0, shielding = 0;
        long energy = 0, quantum = 0, bio = 0, decay = 0;
        var count = 0;

        foreach (var slot in definition.Slots)
        {
            if (slot.Kind != SlotKind.Material || slot.AllowedLedgers.Count != 1)
                continue;
            var t = traits.GetTraits(slot.AllowedLedgers[0]);
            density += t.Density;
            conductivity += t.Conductivity;
            thermal += t.ThermalResistance;
            shielding += t.Shielding;
            energy += t.EnergyOutput;
            quantum += t.QuantumFactor;
            bio += t.BioCompatibility;
            decay += t.DecayPower;
            count++;
        }

        return new BlueprintTraitSum(count, 0, density, conductivity, thermal, shielding, energy, quantum, bio, decay);
    }

    public static BlueprintTraitSum SumTraits(BlueprintGraph graph, MaterialTraitRegistry traits)
    {
        long density = 0, conductivity = 0, thermal = 0, shielding = 0;
        long energy = 0, quantum = 0, bio = 0, decay = 0;

        foreach (var node in graph.Nodes)
        {
            var t = traits.GetTraits(new LedgerId(node.LedgerId));
            density += t.Density;
            conductivity += t.Conductivity;
            thermal += t.ThermalResistance;
            shielding += t.Shielding;
            energy += t.EnergyOutput;
            quantum += t.QuantumFactor;
            bio += t.BioCompatibility;
            decay += t.DecayPower;
        }

        return new BlueprintTraitSum(
            graph.Nodes.Count,
            graph.Links.Count,
            density,
            conductivity,
            thermal,
            shielding,
            energy,
            quantum,
            bio,
            decay);
    }
}
