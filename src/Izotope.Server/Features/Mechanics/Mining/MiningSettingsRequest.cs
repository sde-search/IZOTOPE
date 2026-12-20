namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Тело PUT /api/mechanics/mining/settings.</summary>
public sealed class MiningSettingsRequest
{
    public string? EntityId { get; init; }
    public bool? Enabled { get; init; }
}
