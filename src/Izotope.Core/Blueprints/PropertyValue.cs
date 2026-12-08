namespace Izotope.Core.Blueprints;

/// <summary>
/// Вклад свойства по весам чертежа и живым осям слотов нужных ролей.
/// Ноль — способности нет. Кванты не создаются.
/// </summary>
public static class PropertyValue
{
    public static long Score(
        BlueprintGraph graph,
        GameProperty property,
        IReadOnlyList<PropertyWeight> weights,
        MaterialTraitRegistry traits,
        IReadOnlyList<int>? nodeIds = null)
    {
        var nodes = graph.Nodes.Where(n =>
            nodeIds is { Count: > 0 }
                ? nodeIds.Contains(n.Id)
                : property.ReadRoles.Contains(n.Role)).ToList();
        if (nodes.Count == 0)
            return 0;

        long score = 0;
        foreach (var weight in weights)
        {
            if (weight.Weight == 0)
                continue;
            var rule = property.Axes.First(a => a.Axis == weight.Axis);
            long sum = 0;
            foreach (var node in nodes)
                sum += AxisOf(traits.GetTraits(new Izotope.Core.Constants.LedgerId(node.LedgerId)), rule.Axis);
            var average = sum / nodes.Count;
            if (rule.Invert)
                average = 1000 - average;
            score += average * weight.Weight;
        }

        return score / 1000;
    }

    public static long AxisOf(MaterialTraits traits, string axis) => axis switch
    {
        "density" => traits.Density,
        "conductivity" => traits.Conductivity,
        "thermalResistance" => traits.ThermalResistance,
        "shielding" => traits.Shielding,
        "energyOutput" => traits.EnergyOutput,
        "quantumFactor" => traits.QuantumFactor,
        "bioCompatibility" => traits.BioCompatibility,
        "decayPower" => traits.DecayPower,
        _ => 0,
    };
}
