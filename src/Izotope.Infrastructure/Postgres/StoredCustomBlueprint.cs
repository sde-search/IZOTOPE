namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Лабораторный чертёж, лежащий в PostgreSQL.
/// </summary>
public sealed class StoredCustomBlueprint
{
    public required string BlueprintId { get; init; }
    public required string DisplayName { get; init; }
    public required string Category { get; init; }
    public required string ResultTemplate { get; init; }
    public required string GraphJson { get; init; }
}
