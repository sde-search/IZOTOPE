namespace Izotope.Server.Features.Properties;

/// <summary>Тело черновика свойства.</summary>
public sealed class PropertyDraftRequest
{
    public string Title { get; init; } = "";
    public string Mode { get; init; } = "ratio";
    public int Threshold { get; init; }
    public List<PropertyAxisBody>? Axes { get; init; }
    public List<PropertyWeightBody>? Weights { get; init; }
}
