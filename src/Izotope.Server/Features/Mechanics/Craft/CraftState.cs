namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Состояние механики `craft.tN` в world_entities.state.</summary>
public sealed class CraftState
{
    public CraftOrder? Order { get; set; }
    public int NextOrderNumber { get; set; } = 1;
}
