namespace Izotope.Server.Features.Antenna;

/// <summary>Запрос смены режима антенны.</summary>
public sealed class AntennaModeRequest
{
    public string Mode { get; init; } = "";
    public string? EntityId { get; init; }
}
