namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Строковое представление сущности мира для пакетной вставки в PostgreSQL.
/// Не содержит зависимостей от доменных типов Core (сырые long).
/// </summary>
public sealed class WorldEntityRecord
{
    public long Id { get; init; }
    public string TemplateName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public long X { get; init; }
    public long Y { get; init; }
    public string SlotsJson { get; init; } = "{}";
    public long? ParentEntityId { get; init; }
}