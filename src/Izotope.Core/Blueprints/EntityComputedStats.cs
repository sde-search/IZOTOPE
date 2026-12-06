using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Итоговые целочисленные ТТХ сущности, вычисленные из дерева слотов (SlotNode)
/// и характеристик 58 веществ (MaterialTraitRegistry).
/// </summary>
public sealed class EntityComputedStats
{
    public UInt128 TotalMass { get; init; }
    public long MaxSpeed { get; init; } = 42;
    public UInt128 TankCapacity { get; init; } = new(0, FuelPhysics.DefaultTankCapacity);
    public ScannerSpec ScannerSpec { get; init; } = ScannerSpec.Basic;
    public long FuelDeltaPermille { get; init; }
    public long ShieldRating { get; init; }
    public long BioSupportRating { get; init; }
}
