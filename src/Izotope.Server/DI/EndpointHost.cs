namespace Izotope.Server.DI;

/// <summary>Где поднимать найденный Map*: игра, конструктор или оба.</summary>
[Flags]
public enum EndpointHost
{
    Game = 1,
    Constructors = 2,
    Both = Game | Constructors,
}
