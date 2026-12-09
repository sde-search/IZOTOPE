namespace Izotope.Server.Features.Properties;

/// <summary>Тело свойства-канала: название, вещества и свободный ключ потребителя.</summary>
public sealed class PropertyDraftRequest
{
    public string Title { get; init; } = "";
    public string? Reader { get; init; }
    public List<uint>? Substances { get; init; }
}
