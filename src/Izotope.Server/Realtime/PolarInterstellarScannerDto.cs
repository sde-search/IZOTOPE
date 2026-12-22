using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Блок межзвёздного сканера в полярном снапшоте (без сырых координат).</summary>
public sealed record PolarInterstellarScannerDto
{
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    [JsonPropertyName("reason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    [JsonPropertyName("requiresIdle")]
    public bool RequiresIdle { get; init; } = true;

    [JsonPropertyName("baseRange360")]
    public long BaseRange360 { get; init; }

    [JsonPropertyName("maxBeamRange")]
    public long MaxBeamRange { get; init; }

    [JsonPropertyName("waveSpeedUnitsPerSec")]
    public double WaveSpeedUnitsPerSec { get; init; }

    [JsonPropertyName("pulseSubstanceId")]
    public int PulseSubstanceId { get; init; } = 101;

    [JsonPropertyName("pulseCost")]
    public string PulseCost { get; init; } = "200";

    [JsonPropertyName("pulseCostMultiplier")]
    public int PulseCostMultiplier { get; init; } = 2;

    [JsonPropertyName("availableProtium")]
    public string AvailableProtium { get; init; } = "0";

    [JsonPropertyName("resourceSource")]
    public string ResourceSource { get; init; } = "none";

    [JsonPropertyName("mountedModuleNames")]
    public IReadOnlyList<string> MountedModuleNames { get; init; } = [];
}
