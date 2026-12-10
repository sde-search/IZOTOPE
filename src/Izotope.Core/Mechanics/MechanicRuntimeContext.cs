using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Контекст механики на часовом тике: сущность, состояние, ход и мир.</summary>
public sealed class MechanicRuntimeContext
{
    public required MechanicContext Context { get; init; }
    public required EntityId EntityId { get; init; }
    public string? BlueprintId { get; init; }
    public string StateJson { get; init; } = "{}";
    public long Turn { get; init; }
    public required IWorldView World { get; init; }
}
