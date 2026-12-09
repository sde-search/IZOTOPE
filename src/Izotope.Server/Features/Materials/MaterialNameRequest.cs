namespace Izotope.Server.Features.Materials;

/// <summary>Тело правки имени: только редактируемая часть без префикса.</summary>
public sealed class MaterialNameRequest
{
    public string? Name { get; init; }
}
