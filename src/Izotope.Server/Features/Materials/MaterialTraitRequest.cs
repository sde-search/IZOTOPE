namespace Izotope.Server.Features.Materials;

/// <summary>
/// Правка восьми характеристик одного существующего вещества.
/// </summary>
public sealed class MaterialTraitRequest
{
    public long Density { get; init; }
    public long Conductivity { get; init; }
    public long ThermalResistance { get; init; }
    public long Shielding { get; init; }
    public long EnergyOutput { get; init; }
    public long QuantumFactor { get; init; }
    public long BioCompatibility { get; init; }
    public long DecayPower { get; init; }
}
