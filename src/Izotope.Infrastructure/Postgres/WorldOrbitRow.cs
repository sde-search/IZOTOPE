namespace Izotope.Infrastructure.Postgres;

/// <summary>Лёгкая строка world_entities для часового пересчёта орбит и якорей.</summary>
public sealed class WorldOrbitRow
{
    public long Id { get; init; }
    public string TemplateName { get; init; } = "";
    public long X { get; init; }
    public long Y { get; init; }
    public long? ParentEntityId { get; init; }
    public string State { get; init; } = "{}";
}
