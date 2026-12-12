namespace Izotope.Server.Features.Materials;

/// <summary>Тело правки подписи оси: только отображаемое имя, ключ не меняется.</summary>
public sealed class TraitAxisRequest
{
    public string? Title { get; init; }
}
