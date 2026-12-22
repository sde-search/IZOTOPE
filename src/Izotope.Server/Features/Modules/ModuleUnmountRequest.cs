using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Modules;

/// <summary>Тело POST /api/modules/unmount.</summary>
public sealed record ModuleUnmountRequest
{
    [JsonPropertyName("moduleEntityId")]
    public string ModuleEntityId { get; init; } = "";
}
