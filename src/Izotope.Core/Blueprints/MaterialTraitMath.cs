namespace Izotope.Core.Blueprints;

/// <summary>
/// Проверка и целочисленное усреднение вектора характеристик вещества.
/// </summary>
public static class MaterialTraitMath
{
    public const long Min = 0;
    public const long Max = 1000;

    public static bool TryCreate(
        long density,
        long conductivity,
        long thermalResistance,
        long shielding,
        long energyOutput,
        long quantumFactor,
        long bioCompatibility,
        long decayPower,
        out MaterialTraits traits,
        out string? error)
    {
        traits = default;
        if (!InRange(density) || !InRange(conductivity) || !InRange(thermalResistance) || !InRange(shielding)
            || !InRange(energyOutput) || !InRange(quantumFactor) || !InRange(bioCompatibility) || !InRange(decayPower))
        {
            error = "Каждая характеристика — целое число от 0 до 1000.";
            return false;
        }

        traits = new MaterialTraits(
            density, conductivity, thermalResistance, shielding,
            energyOutput, quantumFactor, bioCompatibility, decayPower);
        error = null;
        return true;
    }

    public static MaterialTraits Weighted(
        IReadOnlyList<(MaterialTraits Traits, ulong Amount)> parts)
    {
        ulong total = 0;
        ulong density = 0, conductivity = 0, thermal = 0, shielding = 0;
        ulong energy = 0, quantum = 0, bio = 0, decay = 0;

        foreach (var (traits, amount) in parts)
        {
            if (amount == 0) continue;
            total += amount;
            density += amount * (ulong)traits.Density;
            conductivity += amount * (ulong)traits.Conductivity;
            thermal += amount * (ulong)traits.ThermalResistance;
            shielding += amount * (ulong)traits.Shielding;
            energy += amount * (ulong)traits.EnergyOutput;
            quantum += amount * (ulong)traits.QuantumFactor;
            bio += amount * (ulong)traits.BioCompatibility;
            decay += amount * (ulong)traits.DecayPower;
        }

        if (total == 0)
            return default;

        return new MaterialTraits(
            (long)(density / total),
            (long)(conductivity / total),
            (long)(thermal / total),
            (long)(shielding / total),
            (long)(energy / total),
            (long)(quantum / total),
            (long)(bio / total),
            (long)(decay / total));
    }

    private static bool InRange(long value) => value >= Min && value <= Max;
}
