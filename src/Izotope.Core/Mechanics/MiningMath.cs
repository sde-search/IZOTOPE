using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>Чистая целочисленная оценка скорости добычи для превью.</summary>
public static class MiningMath
{
    public const int Scale = 1000;

    public static long RatePerHour(
        MiningSettings settings,
        PropertyChannel channel,
        IReadOnlyList<MaterialFill> cells,
        IReadOnlyList<GameProperty> properties,
        MaterialTraitRegistry traits)
    {
        if (channel.CellsMass == UInt128.Zero || channel.EfficiencyPermille <= 0)
            return 0;

        var baseRate = NonNegative(settings.Tier1Rate)
            + NonNegative(settings.Tier2Rate)
            + NonNegative(settings.Tier3Rate);
        if (baseRate == UInt128.Zero)
            return 0;
        if (baseRate > (UInt128)long.MaxValue)
            baseRate = (UInt128)long.MaxValue;

        var traitPermille = WeightedTraitPermille(settings, cells, properties, traits);
        if (traitPermille < 0)
            return 0;
        var influence = settings.CompositionInfluencePermille;
        if (influence < 0)
            influence = 0;
        if (influence > Scale)
            influence = Scale;

        var factorPermille = Scale - influence + influence * traitPermille / Scale;
        var rate = baseRate * (UInt128)channel.EfficiencyPermille / (UInt128)Scale;
        rate = rate * (UInt128)factorPermille / (UInt128)Scale;
        return rate > (UInt128)long.MaxValue ? long.MaxValue : (long)rate;
    }

    /// <summary>Средневзвешенная ось 0..1000; -1 — нет кормящих ячеек (не путать с осью 0).</summary>
    private static long WeightedTraitPermille(
        MiningSettings settings,
        IReadOnlyList<MaterialFill> cells,
        IReadOnlyList<GameProperty> properties,
        MaterialTraitRegistry traits)
    {
        var miningProperties = properties
            .Where(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader),
                MiningSettings.Key,
                StringComparison.Ordinal))
            .ToList();
        var filterByProperty = miningProperties.Count > 0;
        var selected = new List<MaterialFill>();
        var total = UInt128.Zero;

        foreach (var cell in cells)
        {
            if (cell.Mass == UInt128.Zero)
                continue;
            if (filterByProperty && !FeedsAny(cell.LedgerId, miningProperties))
                continue;

            selected.Add(cell);
            total = SaturatingAdd(total, cell.Mass);
        }

        if (total == UInt128.Zero)
            return -1;

        if (total <= UInt128.MaxValue / (UInt128)Scale)
        {
            var weighted = UInt128.Zero;
            foreach (var cell in selected)
            {
                var trait = TraitOf(traits.GetTraits(cell.LedgerId), settings.CompositionTrait);
                weighted = SaturatingAdd(weighted, cell.Mass * (UInt128)trait);
            }

            return ClampTrait((long)(weighted / total));
        }

        // Огромные массы: сдвигаем вправо, чтобы произведение на ось 0..1000 не переполнилось.
        var shift = BitLength(total) - 115;
        if (shift < 0)
            shift = 0;
        var scaledTotal = UInt128.Zero;
        var scaledWeighted = UInt128.Zero;
        foreach (var cell in selected)
        {
            var mass = cell.Mass >> shift;
            if (mass == UInt128.Zero)
                continue;

            var trait = TraitOf(traits.GetTraits(cell.LedgerId), settings.CompositionTrait);
            scaledTotal = SaturatingAdd(scaledTotal, mass);
            scaledWeighted = SaturatingAdd(scaledWeighted, mass * (UInt128)trait);
        }

        if (scaledTotal == UInt128.Zero)
            return -1;

        return ClampTrait((long)(scaledWeighted / scaledTotal));
    }

    private static bool FeedsAny(LedgerId cell, IReadOnlyList<GameProperty> properties)
    {
        foreach (var property in properties)
        {
            foreach (var substance in property.Substances)
            {
                var share = SubstanceComposition.FeedSharePermille(cell, substance);
                if (SubstanceComposition.PassesThreshold(share))
                    return true;
            }
        }

        return false;
    }

    private static long TraitOf(MaterialTraits traits, string key)
    {
        var raw = key switch
        {
            TraitAxes.Density => traits.Density,
            TraitAxes.Conductivity => traits.Conductivity,
            TraitAxes.ThermalResistance => traits.ThermalResistance,
            TraitAxes.Shielding => traits.Shielding,
            TraitAxes.EnergyOutput => traits.EnergyOutput,
            TraitAxes.QuantumFactor => traits.QuantumFactor,
            TraitAxes.BioCompatibility => traits.BioCompatibility,
            TraitAxes.DecayPower => traits.DecayPower,
            _ => 0,
        };
        return ClampTrait(raw);
    }

    private static long ClampTrait(long value) =>
        value < 0 ? 0 : value > Scale ? Scale : value;

    private static UInt128 NonNegative(long value) =>
        value <= 0 ? UInt128.Zero : (UInt128)value;

    private static UInt128 SaturatingAdd(UInt128 left, UInt128 right) =>
        right > UInt128.MaxValue - left ? UInt128.MaxValue : left + right;

    private static int BitLength(UInt128 value)
    {
        var bits = 0;
        while (value > UInt128.Zero)
        {
            bits++;
            value >>= 1;
        }

        return bits;
    }
}
