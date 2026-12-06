using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Мутабельный билдер итоговых ТТХ, передаваемый по конвейеру IEntityStatContributor.
/// </summary>
public sealed class EntityComputedStatsBuilder
{
    public UInt128 TotalMass { get; set; }
    public long MaxSpeed { get; set; } = 42;
    public UInt128 TankCapacity { get; set; } = new(0, FuelPhysics.DefaultTankCapacity);
    public ScannerSpec ScannerSpec { get; set; } = ScannerSpec.Basic;
    public long FuelDeltaPermille { get; set; }
    public long ShieldRating { get; set; }
    public long BioSupportRating { get; set; }

    public EntityComputedStats Build() => new()
    {
        TotalMass = TotalMass,
        MaxSpeed = Math.Max(1L, MaxSpeed),
        TankCapacity = TankCapacity > UInt128.Zero ? TankCapacity : new UInt128(0, FuelPhysics.DefaultTankCapacity),
        ScannerSpec = ScannerSpec,
        FuelDeltaPermille = FuelDeltaPermille,
        ShieldRating = ShieldRating,
        BioSupportRating = BioSupportRating,
    };
}
