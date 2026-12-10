using System.Text.Json;

namespace Izotope.Server.Features.Mechanics;

/// <summary>Тело команды механики: сущность и поля по её CommandSchema.</summary>
public sealed class MechanicCommandRequest
{
    /// <summary>Строитель; пусто — корабль игрока.</summary>
    public string? EntityId { get; init; }

    public Dictionary<string, JsonElement>? Fields { get; init; }
}
