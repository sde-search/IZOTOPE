using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class BlueprintObjectStatsTests
{
    [Fact]
    public void Reference_profile_keeps_the_starter_speed()
    {
        var stats = BlueprintObjectStats.FromTraitSum(Profile(density: 500, energy: 100, shield: 400, bio: 100, thermal: 200));
        Assert.Equal(42L, stats.MaxSpeed);
        Assert.Equal(400L, stats.ShieldRating);
        Assert.Equal(100L, stats.BioSupportRating);
        Assert.Equal(-30L, stats.FuelDeltaPermille);
        Assert.Equal(UInt128.Zero, stats.TotalMass);
    }

    [Fact]
    public void Higher_energy_makes_a_faster_object()
    {
        var slow = BlueprintObjectStats.FromTraitSum(Profile(500, 100, 0, 0, 0));
        var fast = BlueprintObjectStats.FromTraitSum(Profile(500, 200, 0, 0, 0));
        Assert.True(fast.MaxSpeed > slow.MaxSpeed);
    }

    [Fact]
    public void Filled_mass_keeps_the_mass_based_stats()
    {
        var mass = new EntityComputedStats { TotalMass = new UInt128(0, 5), MaxSpeed = 42, ShieldRating = 9 };
        var resolved = BlueprintObjectStats.ForObject(mass, Profile(100, 1000, 1000, 1000, 1000));
        Assert.Equal(42L, resolved.MaxSpeed);
        Assert.Equal(9L, resolved.ShieldRating);
    }

    [Fact]
    public void Definition_profile_uses_the_required_substance()
    {
        var def = new BlueprintDefinition
        {
            BlueprintId = "bp_lab_test",
            Category = "Custom",
            ResultTemplate = "ShipModule",
            Slots =
            [
                new BlueprintSlotDef
                {
                    SlotId = "n1",
                    Kind = SlotKind.Material,
                    AllowedLedgers = [SubstanceLedgers.Bullder],
                },
            ],
        };
        var sum = BlueprintGraphRules.FromMaterialSlots(def, MaterialTraitRegistry.Baseline);
        var traits = MaterialTraitRegistry.Baseline.GetTraits(SubstanceLedgers.Bullder);
        Assert.Equal(traits.Density, sum.Density);
        Assert.Equal(1, sum.SlotCount);
    }

    private static BlueprintTraitSum Profile(long density, long energy, long shield, long bio, long thermal) =>
        new(1, 0, density, 0, thermal, shield, energy, 0, bio, 0);
}
