namespace Izotope.Server.Models;

/// <summary>
/// Модель аутентифицированного игрока, сохраняемая в HttpContext.Items.
/// </summary>
public sealed class AuthenticatedPlayer
{
    public long PlayerId { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public long ShipEntityId { get; init; }
    public string KeyPrefix { get; init; } = string.Empty;
}