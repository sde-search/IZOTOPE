namespace Izotope.Core.Simulation;

/// <summary>
/// План изменений, возвращаемый фазой.
/// Содержит список переводов в леджере и список изменений метаданных в PostgreSQL.
/// Применяется в Imperative Shell после успешного расчета всех фаз.
/// </summary>
public record ExecutionPlan(
    IReadOnlyList<TransferOperation> Transfers,
    IReadOnlyList<MetadataChange> MetadataChanges
);
