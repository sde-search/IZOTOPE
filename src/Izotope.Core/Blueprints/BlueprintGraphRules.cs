using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Проверка плоского списка ячеек чертежа и проекция в игровой чертёж.
/// Каждая ячейка обязательна: вещество из реестра 58 и масса больше нуля.
/// </summary>
public static class BlueprintGraphRules
{
    public const int MaxNodes = 48;
    public const int MaxRoles = 10;
    public const int MaxRoleLength = 40;

    /// <summary>Роль либо пустая строка (если роли не заданы), либо `[a-z0-9_.-]{1,40}`.</summary>
    public static bool IsValidRole(string? role)
    {
        if (string.IsNullOrEmpty(role) || role.Length > MaxRoleLength)
            return false;
        foreach (var ch in role)
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.' or '-')
                continue;
            return false;
        }

        return true;
    }

    /// <summary>Потолок массы одной ячейки: 10^30 квантов. Защищает суммы и массу×плотность от переполнения.</summary>
    public static readonly UInt128 MaxCellMass = UInt128.Parse("1000000000000000000000000000000");

    public static readonly string[] Categories =
    [
        "Ship", "Hull", "Engine", "Scanner", "Tank", "LifeSupport", "Utility", "Custom",
        "Star", "Planet", "Base",
    ];

    private static readonly HashSet<uint> KnownLedgers = SubstanceLedgers.AllSubstances.Select(s => s.Value).ToHashSet();

    public static string TemplateFor(string category) => category switch
    {
        "Ship" => EntityTemplates.PlayerShip,
        "Star" => EntityTemplates.Star,
        "Planet" => EntityTemplates.RockyPlanet,
        "Base" => EntityTemplates.Base,
        "Hull" or "Engine" or "Scanner" or "Tank" or "LifeSupport" or "Utility" =>
            EntityTemplates.ShipModule,
        _ => EntityTemplates.ShipModule,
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
            errors.Add($"В чертеже от 1 до {MaxNodes} ячеек.");

        if (graph.Roles.Count > MaxRoles)
            errors.Add($"Ролей не больше {MaxRoles}.");
        var roles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in graph.Roles)
        {
            if (!IsValidRole(role))
                errors.Add($"Роль «{role}»: только a-z, 0-9, _, ., - (до {MaxRoleLength} символов).");
            else if (!roles.Add(role))
                errors.Add($"Роль «{role}» повторяется.");
        }

        var ids = new HashSet<int>();
        foreach (var node in graph.Nodes)
        {
            if (!ids.Add(node.Id))
                errors.Add($"Ячейка #{node.Id} повторяется.");
            if (string.IsNullOrWhiteSpace(node.Label) || node.Label.Trim().Length > 40)
                errors.Add($"Метка ячейки #{node.Id}: от 1 до 40 символов.");
            if (!KnownLedgers.Contains(node.LedgerId))
                errors.Add($"Ячейка #{node.Id}: вещество {node.LedgerId} не из реестра 58.");
            if (node.RandomSubstance != null)
            {
                errors.AddRange(RandomSubstanceRules.Validate(node.RandomSubstance)
                    .Select(error => $"Ячейка #{node.Id}: {error}"));
            }
            if (node.Mass == UInt128.Zero)
            {
                if (node.RandomMass == null)
                    errors.Add($"Ячейка #{node.Id}: нужна масса или случайная масса.");
                else
                {
                    errors.AddRange(RandomRules.Validate(node.RandomMass)
                        .Select(error => $"Ячейка #{node.Id}: {error}"));
                    if (node.RandomMass.Min == UInt128.Zero
                        || node.RandomMass.Values.Any(value => value.Value == UInt128.Zero))
                        errors.Add($"Ячейка #{node.Id}: случайная масса должна быть больше нуля.");
                    if (node.RandomMass.Max > MaxCellMass)
                        errors.Add($"Ячейка #{node.Id}: масса не больше 10^30 квантов.");
                }
            }
            else if (node.Mass > MaxCellMass)
            {
                errors.Add($"Ячейка #{node.Id}: масса не больше 10^30 квантов.");
            }
        }

        return errors;
    }

    /// <summary>Итоговое вещество ячейки: базовый LedgerId или выбранный по RandomSubstance.</summary>
    public static uint ResolveLedgerId(BlueprintGraphNode node, UInt128 seed)
    {
        if (node.RandomSubstance == null)
            return node.LedgerId;
        return RandomSubstanceRules.Choose(node.RandomSubstance, seed);
    }

    public static BlueprintDefinition ToDefinition(string blueprintId, string category, BlueprintGraph graph)
    {
        var slots = graph.Nodes
            .OrderBy(n => n.Id)
            .Select(n =>
            {
                var random = n.Mass == UInt128.Zero ? n.RandomMass : null;
                return new BlueprintSlotDef
                {
                    SlotId = "n" + n.Id,
                    Kind = SlotKind.Material,
                    Required = true,
                    AllowedLedgers = [new LedgerId(n.LedgerId)],
                    MinMass = random?.Min ?? UInt128.One,
                    MaxMass = random?.Max ?? UInt128.MaxValue,
                };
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

    /// <summary>
    /// Чистая конверсия ячеек в дерево слотов: ключ «n{Id}», вещество и масса как есть.
    /// Никаких округлений и потерь — сумма масс слотов равна сумме масс ячеек.
    /// </summary>
    public static SlotNode ToSlotNode(BlueprintGraph graph, string blueprintId = "")
    {
        var materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        foreach (var node in graph.Nodes.OrderBy(n => n.Id))
        {
            var mass = node.Mass == UInt128.Zero && node.RandomMass != null
                ? node.RandomMass.Min
                : node.Mass;
            materials["n" + node.Id] = new MaterialFill(new LedgerId(node.LedgerId), mass);
        }

        return new SlotNode
        {
            BlueprintId = blueprintId,
            Materials = materials,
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
            0,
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
