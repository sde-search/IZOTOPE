using Izotope.Core.Blueprints;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Провайдер вычисляемых ТТХ корабля из его дерева слотов (world_entities.slots).
/// Фолбэк к дефолтным ТТХ (MaxSpeed=42, TankCapacity=10_000, ScannerSpec.Basic),
/// если слоты пусты (старый мир до миграции).
/// </summary>
public sealed class ShipStatsProvider
{
    private readonly WorldRepository _worldRepo;

    public ShipStatsProvider(WorldRepository worldRepo)
    {
        _worldRepo = worldRepo;
    }

    public async Task<EntityComputedStats> GetShipStatsAsync(long shipEntityId, CancellationToken ct = default)
    {
        var record = await _worldRepo.GetEntityWithSlotsAsync(shipEntityId, ct);
        if (record == null)
            return DefaultStats();

        if (record.SlotsJson == null || record.SlotsJson == "{}")
            return DefaultStats();

        var node = BlueprintSerializer.Deserialize(record.SlotsJson);
        if (node == null)
            return DefaultStats();

        return EntityStatsCalculator.Default.Calculate(node);
    }

    private static EntityComputedStats DefaultStats() => new EntityComputedStatsBuilder().Build();
}