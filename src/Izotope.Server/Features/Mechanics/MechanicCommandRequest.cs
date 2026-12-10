namespace Izotope.Server.Features.Mechanics;

/// <summary>Тело команды механики: поля по её CommandSchema.</summary>
public sealed class MechanicCommandRequest
{
    public Dictionary<string, string>? Fields { get; init; }
}
