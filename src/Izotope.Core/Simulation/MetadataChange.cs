using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Изменение метаданных в PostgreSQL.
/// </summary>
public readonly record struct MetadataChange(
    string TableName,
    string Operation,
    EntityId EntityId,
    string PayloadJson
);
