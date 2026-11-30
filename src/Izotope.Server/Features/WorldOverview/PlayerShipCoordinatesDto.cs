using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Координаты корабля игрока в мире.
/// </summary>
public sealed class PlayerShipCoordinatesDto
{
    /// <summary>ID корабля.</summary>
    [JsonPropertyName("entityId")]
    public required EntityId EntityId { get; init; }

    /// <summary>Координата X.</summary>
    [JsonPropertyName("x")]
    public long X { get; init; }

    /// <summary>Координата Y.</summary>
    [JsonPropertyName("y")]
    public long Y { get; init; }
}