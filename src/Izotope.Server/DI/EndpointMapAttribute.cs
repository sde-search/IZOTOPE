namespace Izotope.Server.DI;

/// <summary>Хост для авто-Map. Без атрибута метод считается игровым.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class EndpointMapAttribute : Attribute
{
    public EndpointHost Host { get; }

    public EndpointMapAttribute(EndpointHost host = EndpointHost.Game) => Host = host;
}
