namespace Izotope.Core.Mechanics;

/// <summary>Механика, которая принимает команду игрока и возвращает эффекты.</summary>
public interface ICommandMechanic : IMechanic
{
    IReadOnlyList<CommandField> CommandSchema { get; }
    IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext context);
}
