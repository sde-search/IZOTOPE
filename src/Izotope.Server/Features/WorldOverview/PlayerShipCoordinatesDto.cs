using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Стабильный глиф сектора корабля игрока в мире.
/// </summary>
public sealed class PlayerShipCoordinatesDto
{
    /// <summary>ID корабля.</summary>
    [JsonPropertyName("entityId")]
    public required EntityId EntityId { get; init; }

    /// <summary>Стабильный глиф сектора (координаты скрыты).</summary>
    [JsonPropertyName("glyph")]
    public required string Glyph { get; init; }
}