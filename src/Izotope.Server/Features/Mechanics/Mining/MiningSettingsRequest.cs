using System.Text.Json;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Тело PUT /api/mechanics/mining/settings.</summary>
public sealed class MiningSettingsRequest
{
    public string? EntityId { get; init; }
    public bool? Enabled { get; init; }

    /// <summary>Ключ канала (`mining.t1` / `t2` / `t3`). Нужен при сбросе вещества.</summary>
    public string? Key { get; init; }

    /// <summary>LedgerId выбранного вещества (число или строка); null/"" — сбросить выбор.</summary>
    public JsonElement Substance { get; init; }
}
