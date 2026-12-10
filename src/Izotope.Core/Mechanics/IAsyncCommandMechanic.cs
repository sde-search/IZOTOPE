namespace Izotope.Core.Mechanics;

/// <summary>Командная механика, которой нужен доступ к миру (цель, площадка) — асинхронный вариант.</summary>
public interface IAsyncCommandMechanic : ICommandMechanic
{
    Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct = default);
}
