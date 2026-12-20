namespace Izotope.Infrastructure.Postgres;

/// <summary>Строка таблицы sim_accumulators.</summary>
public sealed record SimulationAccumulatorRecord(
    long EntityId,
    string StateJson,
    DateTimeOffset UpdatedAtUtc);
