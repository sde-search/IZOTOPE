namespace Izotope.Core.Mechanics;

/// <summary>Механика, которая работает на часовом тике и возвращает эффекты.</summary>
public interface ITurnMechanic : IMechanic
{
    IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context);
}
