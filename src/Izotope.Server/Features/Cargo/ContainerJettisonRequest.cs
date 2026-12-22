using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Cargo;

/// <summary>Тело POST /api/containers/jettison.</summary>
public sealed record ContainerJettisonRequest
{
    [JsonPropertyName("shipEntityId")]
    public string? ShipEntityId { get; init; }

    [JsonPropertyName("containerEntityId")]
    public string ContainerEntityId { get; init; } = "";

    [JsonPropertyName("items")]
    public IReadOnlyList<ContainerItemRequest>? Items { get; init; }
}
