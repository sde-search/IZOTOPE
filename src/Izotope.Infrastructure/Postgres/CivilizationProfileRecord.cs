namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Профиль NPC-цивилизации (civilization_profiles): метаданные и персона, без балансов.
/// </summary>
public sealed class CivilizationProfileRecord
{
    public long EntityId { get; init; }
    public long HostEntityId { get; init; }
    public string Kind { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? PersonaText { get; init; }
    public string? PersonaJson { get; init; }
    public int PromptVersion { get; init; } = 1;
    public long CreatedTurn { get; init; }
    public long? OwnerPlayerId { get; init; }
    public DateTime CreatedAt { get; init; }
}
