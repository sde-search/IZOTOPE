using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Payload события entity.fuel.updated (семантика бака v2).</summary>
public sealed record FuelUpdatedPayload
{
    [JsonPropertyName("entityId")]
    public required string EntityId { get; init; }

    [JsonPropertyName("stateVersion")]
    public int StateVersion { get; init; } = 2;

    [JsonPropertyName("protiumLedgerId")]
    public uint ProtiumLedgerId { get; init; } = 101;

    [JsonPropertyName("accountBalance101")]
    public required string AccountBalance101 { get; init; }

    [JsonPropertyName("installedCell101")]
    public required string InstalledCell101 { get; init; }

    [JsonPropertyName("fill")]
    public required string Fill { get; init; }

    [JsonPropertyName("cargoProtium")]
    public required string CargoProtium { get; init; }

    [JsonPropertyName("tankCapacity")]
    public required string TankCapacity { get; init; }

    [JsonPropertyName("burnPerHour")]
    public required string BurnPerHour { get; init; }

    [JsonPropertyName("harvestPerHour")]
    public required string HarvestPerHour { get; init; }

    [JsonPropertyName("inTransit")]
    public bool InTransit { get; init; }

    [JsonPropertyName("totalMass")]
    public required string TotalMass { get; init; }
}
