namespace Izotope.Core.Mechanics;

/// <summary>Механика тика, которой нужен доступ к миру — асинхронный вариант.</summary>
public interface IAsyncTurnMechanic : ITurnMechanic
{
    Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext context,
        CancellationToken ct = default);
}
