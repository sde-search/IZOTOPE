using Izotope.Core.Blueprints;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Провайдер вычисляемых ТТХ корабля из его дерева слотов (world_entities.slots).
/// Если в слотах уже есть масса, ТТХ считает EntityStatsCalculator по векторам веществ.
/// Если массы нет, объект получает ТТХ из профиля чертежа (BlueprintObjectStats).
/// Пустые слоты `{}` остаются на фолбэке MaxSpeed=42 и TankCapacity=10_000.
/// </summary>
public sealed class ShipStatsProvider
{
    private readonly WorldRepository _worldRepo;
    private readonly CustomBlueprintRepository? _lab;

    public ShipStatsProvider(WorldRepository worldRepo, CustomBlueprintRepository? lab = null)
    {
        _worldRepo = worldRepo;
        _lab = lab;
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

        var massStats = EntityStatsCalculator.Default.Calculate(node);
        var profile = await ProfileAsync(node.BlueprintId, ct);
        return BlueprintObjectStats.ForObject(massStats, profile);
    }

    private async Task<BlueprintTraitSum> ProfileAsync(string blueprintId, CancellationToken ct)
    {
        if (CustomBlueprintId.IsLabId(blueprintId) && _lab != null)
        {
            var row = await _lab.FindAsync(blueprintId, ct);
            var graph = row == null ? null : CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
            if (row != null && graph != null && BlueprintGraphRules.Validate(graph, row.Category).Count == 0)
                return BlueprintGraphRules.SumTraits(graph, MaterialTraitRegistry.Default);
        }

        var builtin = BlueprintRegistry.Default.Get(blueprintId);
        return builtin == null
            ? default
            : BlueprintGraphRules.FromMaterialSlots(builtin, MaterialTraitRegistry.Default);
    }

    private static EntityComputedStats DefaultStats() => new EntityComputedStatsBuilder().Build();
}