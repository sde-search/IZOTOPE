namespace Izotope.Server.Features.Mechanics.Objects;

/// <summary>Элемент списка своих объектов: корабль игрока и сущности с его контроллером.</summary>
public sealed class OwnedObjectDto
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string TemplateName { get; init; } = "";
    public string? BlueprintId { get; init; }
    public string Glyph { get; init; } = "";
    public string? ParentEntityId { get; init; }
    public string? ParentName { get; init; }
    public IReadOnlyList<MountedModuleDto> MountedModules { get; init; } = [];
    public bool IsShip { get; init; }
    public bool HasAi { get; init; }
    public bool HasMining { get; init; }
    public bool HasCargo { get; init; }
    public bool HasSpeed { get; init; }
    public bool InTransit { get; init; }
    public string CourseMode { get; init; } = "idle";
    public string PlanetStatus { get; init; } = "space";
    public string? PlanetId { get; init; }
    public string? PlanetName { get; init; }
    public IReadOnlyList<string> Mechanics { get; init; } = [];
}
