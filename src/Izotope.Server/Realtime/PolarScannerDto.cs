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

    /// <summary>Protium 101, доступный сканеру строго из трюма (Issue #71).</summary>
    [JsonPropertyName("cargoProtium")]
    public string CargoProtium { get; init; } = "0";

    [JsonPropertyName("hasCargo")]
    public bool HasCargo { get; init; }

    [JsonPropertyName("hasTank")]
    public bool HasTank { get; init; }

    /// <summary>Фактическая цена импульса с учётом ScannerSpec наблюдателя.</summary>
    [JsonPropertyName("effectivePulseFuelCost")]
    public string EffectivePulseFuelCost { get; init; } = "0";

    /// <summary>Межзвёздный режим свойства scan (дальность, цена ×2, источник Protium 101).</summary>
    [JsonPropertyName("interstellar")]
    public PolarInterstellarScannerDto Interstellar { get; init; } = new();
}
