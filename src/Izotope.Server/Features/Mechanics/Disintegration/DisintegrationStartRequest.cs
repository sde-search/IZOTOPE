namespace Izotope.Server.Features.Mechanics.Disintegration;

/// <summary>Запрос запуска расщепления: сущность, количество сырья и источник.</summary>
public sealed class DisintegrationStartRequest
{
    public string? EntityId { get; set; }
    public string? Amount { get; set; }
    public string? SourceEntityId { get; set; }
}
