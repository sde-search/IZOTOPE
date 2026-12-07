namespace Izotope.Core.Blueprints;

/// <summary>
/// Сумма векторов веществ, требуемых слотами. Без массы: по одному вектору на слот.
/// </summary>
public readonly record struct BlueprintTraitSum(
    int SlotCount,
    int LinkCount,
    long Density,
    long Conductivity,
    long ThermalResistance,
    long Shielding,
    long EnergyOutput,
    long QuantumFactor,
    long BioCompatibility,
    long DecayPower);
