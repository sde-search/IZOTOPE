namespace Izotope.Infrastructure.Postgres;

/// <summary>Постоянно открытый игроком объект (player_discovered_entities). Координаты не покидают сервер.</summary>
public sealed class PlayerDiscoveredEntityRecord
{
    public long PlayerId { get; init; }
    public long EntityId { get; init; }
    public string EntityKind { get; init; } = string.Empty;
    public string TargetGlyph { get; init; } = string.Empty;
    public long TargetX { get; init; }
    public long TargetY { get; init; }
    public DateTimeOffset DiscoveredAtUtc { get; init; }
    public string? DisplayName { get; init; }
    public string? CompositionSnapshotJson { get; init; }
    public DateTimeOffset? LastScannedAtUtc { get; init; }
    public bool CompositionRevealed { get; init; } = true;
}
