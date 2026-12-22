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
