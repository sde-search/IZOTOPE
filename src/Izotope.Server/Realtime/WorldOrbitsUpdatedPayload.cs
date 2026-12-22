using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Лёгкое уведомление об орбитальном сдвиге без координат и id сущностей.</summary>
public sealed record WorldOrbitsUpdatedPayload
{
    [JsonPropertyName("simSeconds")]
    public long SimSeconds { get; init; }

    [JsonPropertyName("movedCount")]
    public int MovedCount { get; init; }
}
