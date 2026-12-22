using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Cargo;

/// <summary>Позиция сброса в контейнер: вещество и количество (UInt128 строкой).</summary>
public sealed record ContainerItemRequest
{
    [JsonPropertyName("ledgerId")]
    public string LedgerId { get; init; } = "";

    [JsonPropertyName("amount")]
    public string Amount { get; init; } = "";
}
