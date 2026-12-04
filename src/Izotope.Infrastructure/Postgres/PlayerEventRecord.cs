namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Запись постоянного внутриигрового журнала событий игрока.
/// </summary>
public sealed class PlayerEventRecord
{
    public long Id { get; init; }
    public long PlayerId { get; init; }
    public long Turn { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }
}
