using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Properties;

/// <summary>Тело свойства-канала: название, вещества, свободный ключ и параметры механики.</summary>
public sealed class PropertyDraftRequest
{
    public string Title { get; init; } = "";
    public string? Reader { get; init; }
    public string? Description { get; init; }
    public bool? Automatable { get; init; }

    [JsonPropertyName("params")]
    public Dictionary<string, string>? Parameters { get; init; }

    public List<uint>? Substances { get; init; }
}
