using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Cargo;

/// <summary>Тело POST /api/containers/transfer.</summary>
public sealed record ContainerTransferRequest
{
    [JsonPropertyName("observerEntityId")]
    public string? ObserverEntityId { get; init; }

    [JsonPropertyName("containerEntityId")]
    public string ContainerEntityId { get; init; } = "";

    [JsonPropertyName("action")]
    public string Action { get; init; } = "";

    [JsonPropertyName("ledgerId")]
    public string LedgerId { get; init; } = "";

    [JsonPropertyName("amount")]
    public string Amount { get; init; } = "";
}
