using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Admin;

/// <summary>Запрос пересборки мира: обязательное подтверждение и опциональные настройки.</summary>
public sealed class AdminRegenerateRequest
{
    public string? Confirm { get; init; }
    public WorldSettings? Settings { get; init; }
}
