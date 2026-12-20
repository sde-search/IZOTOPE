using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Одна строка изменения трюма в entity.cargo.delta.</summary>
public sealed record CargoDeltaLine
{
    [JsonPropertyName("ledgerId")]
    public uint LedgerId { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("delta")]
    public required string Delta { get; init; }

    [JsonPropertyName("balance")]
    public required string Balance { get; init; }

    [JsonPropertyName("reason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }
}
