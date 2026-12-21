using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Топливный блок своей цели в карточке /api/radar/contact.</summary>
public sealed record RadarContactFuelDto
{
    [JsonPropertyName("protium")]
    public required string Protium { get; init; }

    [JsonPropertyName("tankCapacity")]
    public required string TankCapacity { get; init; }

    [JsonPropertyName("cargoProtium")]
    public required string CargoProtium { get; init; }

    [JsonPropertyName("slag")]
    public required string Slag { get; init; }

    [JsonPropertyName("burnPerHour")]
    public required string BurnPerHour { get; init; }

    [JsonPropertyName("harvestPerHour")]
    public required string HarvestPerHour { get; init; }

    [JsonPropertyName("inTransit")]
    public bool InTransit { get; init; }
}
