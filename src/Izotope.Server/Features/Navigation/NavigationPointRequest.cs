namespace Izotope.Server.Features.Navigation;

/// <summary>Тело POST /api/navigation/point: только полярный вектор без сырых x/y.</summary>
public sealed class NavigationPointRequest
{
    public string? EntityId { get; init; }
    public int BearingMillideg { get; init; }
    public long Distance { get; init; }
}
