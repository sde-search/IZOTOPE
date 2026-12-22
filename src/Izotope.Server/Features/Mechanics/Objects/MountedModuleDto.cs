namespace Izotope.Server.Features.Mechanics.Objects;

/// <summary>Краткая карточка ShipModule, смонтированного на корабле-носителе.</summary>
public sealed class MountedModuleDto
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? BlueprintId { get; init; }
    public string Mass { get; init; } = "0";
    public IReadOnlyList<string> Mechanics { get; init; } = [];
}
