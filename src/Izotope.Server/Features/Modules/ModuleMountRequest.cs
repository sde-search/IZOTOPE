using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Modules;

/// <summary>Тело POST /api/modules/mount.</summary>
public sealed record ModuleMountRequest
{
    [JsonPropertyName("shipEntityId")]
    public string ShipEntityId { get; init; } = "";

    [JsonPropertyName("moduleEntityId")]
    public string ModuleEntityId { get; init; } = "";
}
