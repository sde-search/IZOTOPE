namespace Izotope.Server.Features.Turns;

/// <summary>
/// Независимая серверная фаза расчёта часового хода.
/// Новые игровые механики (цивилизации, челноки, клонилки, баффы) добавляются
/// как отдельные реализации этого интерфейса без правки TurnProcessor.
/// </summary>
public interface IServerTurnPhase
{
    int Order { get; }
    Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default);
}
