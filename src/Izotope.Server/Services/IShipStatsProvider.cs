using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>Актуальные ТТХ корабля для фаз хода и API.</summary>
public interface IShipStatsProvider
{
    Task<EntityComputedStats> GetShipStatsAsync(long shipEntityId, CancellationToken ct = default);
}
