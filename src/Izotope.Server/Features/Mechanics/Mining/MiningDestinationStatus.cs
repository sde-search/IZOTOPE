namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Назначение добычи в статусе: свой трюм, счёт корабля владельца или нет назначения.</summary>
public sealed class MiningDestinationStatus
{
    public string Kind { get; init; } = MiningDestination.NoneKind;
    public string? EntityId { get; init; }
    public bool Limited { get; init; }
    public string? Capacity { get; init; }
    public string? Used { get; init; }
    public string? Free { get; init; }
}
