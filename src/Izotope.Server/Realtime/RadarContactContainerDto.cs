using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Публичный контейнер в карточке контакта: без сырых координат.</summary>
public sealed record RadarContactContainerDto
{
    [JsonPropertyName("isPublic")]
    public bool IsPublic { get; init; }

    [JsonPropertyName("canInteract")]
    public bool CanInteract { get; init; }

    [JsonPropertyName("interactRadius")]
    public long InteractRadius { get; init; }
}
