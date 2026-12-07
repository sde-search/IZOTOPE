namespace Izotope.Server.Features.Properties;

/// <summary>Тело черновика свойства.</summary>
public sealed class PropertyDraftRequest
{
    public string Title { get; init; } = "";
    public List<PropertyAxisBody>? Axes { get; init; }
}
