namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>Тело POST /api/mechanics/ai/control.</summary>
public sealed class AiControlRequest
{
    public string? EntityId { get; init; }
    public string? Action { get; init; }
}
