namespace Izotope.Server.Features.Properties;

/// <summary>Тело черновика свойства: название и вещества, ячейки которых его кормят.</summary>
public sealed class PropertyDraftRequest
{
    public string Title { get; init; } = "";
    public List<uint>? Substances { get; init; }
}
