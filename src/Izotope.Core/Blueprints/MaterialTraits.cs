namespace Izotope.Core.Blueprints;

/// <summary>
/// Целочисленный вектор физических и игровых характеристик вещества (шкала 0..1000).
/// Никаких float/double/decimal.
/// </summary>
public readonly record struct MaterialTraits(
    long Density,
    long Conductivity,
    long ThermalResistance,
    long Shielding,
    long EnergyOutput,
    long QuantumFactor,
    long BioCompatibility,
    long DecayPower);
