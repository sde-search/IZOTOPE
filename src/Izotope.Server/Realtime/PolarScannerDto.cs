using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Параметры сканера для полярного радара (бюджет мощности 100% и дальность луча).</summary>
public sealed record PolarScannerDto
{
    [JsonPropertyName("nearPassiveRadius")]
    public long NearPassiveRadius { get; init; } = 300;

    [JsonPropertyName("baseRange360")]
    public long BaseRange360 { get; init; } = 1_000;

    [JsonPropertyName("maxBeamRange")]
    public long MaxBeamRange { get; init; } = 36_000;

    [JsonPropertyName("minSectorDeg")]
    public int MinSectorDeg { get; init; } = 10;

    [JsonPropertyName("scannerPowerPercent")]
    public int ScannerPowerPercent { get; init; } = 100;

    [JsonPropertyName("pulseFuelCost")]
    public long PulseFuelCost { get; init; } = 100;
}
