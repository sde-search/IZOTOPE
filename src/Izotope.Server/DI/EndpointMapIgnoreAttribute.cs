namespace Izotope.Server.DI;

/// <summary>Не сканировать: метод уже вызывается из другого Map*.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class EndpointMapIgnoreAttribute : Attribute;
