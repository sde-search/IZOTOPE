using System.Text.Json.Serialization;
using Izotope.Core.Constants;

namespace Izotope.Server.Features.Auth;

/// <summary>
/// Ответ эндпоинта GET /api/auth/me.
/// </summary>
public sealed class PlayerMeResponse
{
    [JsonPropertyName("playerId")]
    public required EntityId PlayerId { get; init; }

    [JsonPropertyName("displayName")]
    public required string DisplayName { get; init; }

    [JsonPropertyName("shipEntityId")]
    public required EntityId ShipEntityId { get; init; }

    [JsonPropertyName("keyPrefix")]
    public required string KeyPrefix { get; init; }
}