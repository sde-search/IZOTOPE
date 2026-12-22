using Izotope.Core.Blueprints;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>Масса смонтированных ShipModule из их слотов (без переводов леджера).</summary>
internal static class ModuleMass
{
    public static UInt128 Of(WorldEntityRecord module)
    {
        var node = BlueprintSerializer.Deserialize(module.SlotsJson);
        if (node == null)
            return UInt128.Zero;
        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        var total = UInt128.Zero;
        foreach (var mass in materials.Values)
            total += mass;
        return total;
    }

    public static async Task<UInt128> ForShipAsync(
        WorldRepository? world, long shipId, CancellationToken ct = default)
    {
        if (world == null)
            return UInt128.Zero;
        var modules = await world.GetMountedModulesAsync(shipId, ct);
        var total = UInt128.Zero;
        foreach (var module in modules)
            total += Of(module);
        return total;
    }
}
