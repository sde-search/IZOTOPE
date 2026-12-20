namespace Izotope.Core.Simulation;

/// <summary>
/// Легаси (issue #11). Живой ход его не вызывает и не регистрирует. Новая механика — <c>ITurnMechanic</c>.
/// Интерфейс фазы расчета хода в 00:00 (WEGO-цикл).
/// Каждая фаза выполняется строго по очереди, заданной атрибутом <see cref="TurnPhaseOrderAttribute"/>.
/// </summary>
public interface ITurnPhase
{
    /// <summary>
    /// Выполнить фазу расчета хода.
    /// </summary>
    /// <param name="context">Контекст текущего хода (номер хода, состояние сущностей до фазы).</param>
    /// <returns>План изменений для применения к базам данных.</returns>
    Task<ExecutionPlan> ExecuteAsync(TurnContext context);
}

/// <summary>
/// Контекст выполнения фазы хода.
/// </summary>
/// <param name="TurnNumber">Номер текущего хода.</param>
/// <param name="Timestamp">Метка времени начала расчета.</param>
public readonly record struct TurnContext(ulong TurnNumber, DateTimeOffset Timestamp);

/// <summary>
/// План изменений, возвращаемый фазой.
/// Содержит список переводов в TigerBeetle и список изменений метаданных в PostgreSQL.
/// Применяется в Imperative Shell после успешного расчета всех фаз.
/// </summary>
public record ExecutionPlan(
    IReadOnlyList<TransferOperation> Transfers,
    IReadOnlyList<MetadataChange> MetadataChanges
);

/// <summary>
/// Операция перевода между счетами в TigerBeetle.
/// </summary>
/// <param name="DebitAccount">Счет списания.</param>
/// <param name="CreditAccount">Счет зачисления.</param>
/// <param name="Amount">Количество квантов.</param>
/// <param name="Flags">Флаги перевода (Linked, etc.).</param>
public readonly record struct TransferOperation(
    Constants.AccountId DebitAccount,
    Constants.AccountId CreditAccount,
    Constants.QuantumMass Amount,
    uint Flags
);

/// <summary>
/// Изменение метаданных в PostgreSQL.
/// </summary>
public readonly record struct MetadataChange(
    string TableName,
    string Operation,
    string EntityId,
    string PayloadJson
);