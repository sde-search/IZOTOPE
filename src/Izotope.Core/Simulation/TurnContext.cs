namespace Izotope.Core.Simulation;

/// <summary>
/// Контекст выполнения фазы хода.
/// </summary>
/// <param name="TurnNumber">Номер текущего хода.</param>
/// <param name="Timestamp">Метка времени начала расчета.</param>
public readonly record struct TurnContext(ulong TurnNumber, DateTimeOffset Timestamp);
