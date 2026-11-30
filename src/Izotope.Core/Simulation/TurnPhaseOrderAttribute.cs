namespace Izotope.Core.Simulation;

/// <summary>
/// Определяет порядок выполнения фазы хода в конвейере ITurnPhase.
/// Фазы выполняются в порядке возрастания Order.
/// </summary>
/// <param name="Order">Порядковый номер фазы. Меньшее значение = раньше.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class TurnPhaseOrderAttribute(int Order) : Attribute
{
    /// <summary>
    /// Порядковый номер фазы.
    /// </summary>
    public int Order { get; } = Order;
}