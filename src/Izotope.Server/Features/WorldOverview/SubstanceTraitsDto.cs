using System.Text.Json.Serialization;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>Восемь осей характеристик вещества (шкала 0..1000).</summary>
public sealed class SubstanceTraitsDto
{
    [JsonPropertyName("density")]
    public long Density { get; init; }

    [JsonPropertyName("conductivity")]
    public long Conductivity { get; init; }

    [JsonPropertyName("thermalResistance")]
    public long ThermalResistance { get; init; }

    [JsonPropertyName("shielding")]
    public long Shielding { get; init; }

    [JsonPropertyName("energyOutput")]
    public long EnergyOutput { get; init; }

    [JsonPropertyName("quantumFactor")]
    public long QuantumFactor { get; init; }

    [JsonPropertyName("bioCompatibility")]
    public long BioCompatibility { get; init; }

    [JsonPropertyName("decayPower")]
    public long DecayPower { get; init; }
}
