namespace Izotope.Server.Features.Navigation;

/// <summary>Тело POST /api/navigation/stop (необязательное).</summary>
public sealed class NavigationStopRequest
{
    public string? EntityId { get; init; }
}
