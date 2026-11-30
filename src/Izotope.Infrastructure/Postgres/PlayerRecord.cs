namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Строковое представление записи игрока в таблице players.
/// </summary>
public sealed class PlayerRecord
{
    public long Id { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public long ShipEntityId { get; init; }
    public string KeyHash { get; init; } = string.Empty;
    public string KeyPrefix { get; init; } = string.Empty;
    public bool IsActive { get; init; } = true;
    public DateTime CreatedAt { get; init; }
}