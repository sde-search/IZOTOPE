using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class BlueprintCoreTests
{
    [Fact]
    public void MaterialTraitRegistry_computes_traits_for_all_58_substances()
    {
        var reg = MaterialTraitRegistry.Default;
        foreach (var sub in SubstanceLedgers.AllSubstances)
        {
            var t = reg.GetTraits(sub);
            var sum = t.Density + t.Conductivity + t.ThermalResistance + t.Shielding
                    + t.EnergyOutput + t.QuantumFactor + t.BioCompatibility + t.DecayPower;
            Assert.True(sum > 0, $"Substance {sub.Value} has empty traits");
        }

        var armor = reg.GetTraits(SubstanceLedgers.ArmorPlate);
        var vita = reg.GetTraits(SubstanceLedgers.Vita);
        var qLens = reg.GetTraits(SubstanceLedgers.QuantumLens);
        var bullder = reg.GetTraits(SubstanceLedgers.Bullder);

        Assert.True(armor.Shielding > vita.Shielding);
        Assert.True(vita.BioCompatibility > armor.BioCompatibility);
        Assert.True(qLens.QuantumFactor > bullder.QuantumFactor);
        Assert.True(qLens.Conductivity > bullder.Conductivity);
    }

    [Fact]
    public void Starter_ship_blueprint_is_valid_and_conserves_exact_5M_mass()
    {
        var ship = StarterShipBlueprintFactory.CreateStarterShip();
        var validation = BlueprintValidator.Validate(ship, BlueprintRegistry.Default);

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors));

        var flat = BlueprintValidator.FlattenTotalMaterials(ship);
        Assert.Equal(new UInt128(0, 3_500_000), flat[SubstanceLedgers.Bullder]);
        Assert.Equal(new UInt128(0, 1_000_000), flat[SubstanceLedgers.Circuit]);
        Assert.Equal(new UInt128(0, 500_000), flat[SubstanceLedgers.Vita]);

        var sum = flat.Values.Aggregate(UInt128.Zero, (a, b) => a + b);
        Assert.Equal(new UInt128(0, 5_000_000), sum);
    }

    [Fact]
    public void Validator_rejects_missing_required_slots_wrong_material_wrong_category_and_depth()
    {
        var broken = new SlotNode
        {
            BlueprintId = BlueprintRegistry.ShipStarterId,
            Children = new Dictionary<string, SlotNode>(StringComparer.Ordinal)
            {
                // Неверная категория: Scanner вставлен в слот engine
                ["engine"] = new()
                {
                    BlueprintId = BlueprintRegistry.ScannerModularId,
                    Materials = new Dictionary<string, MaterialFill>
                    {
                        ["logic"] = new(SubstanceLedgers.Vita, 10), // неверное вещество + масса < MinMass
                    },
                },
            },
        };

        var res = BlueprintValidator.Validate(broken, BlueprintRegistry.Default);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("engine") && e.Contains("категория"));
        Assert.Contains(res.Errors, e => e.Contains("hull") && e.Contains("обязательный"));

        // Проверка лимита глубины > MaxDepth
        var deepReg = new BlueprintRegistry();
        deepReg.Register(new BlueprintDefinition
        {
            BlueprintId = "bp_nested",
            Category = "Box",
            ResultTemplate = "Box",
            Slots = [new() { SlotId = "in", Kind = SlotKind.Module, AcceptsCategory = "Box", Required = false }],
        });

        SlotNode leaf = new() { BlueprintId = "bp_nested" };
        for (var i = 0; i < BlueprintValidator.MaxDepth + 2; i++)
            leaf = new() { BlueprintId = "bp_nested", Children = new Dictionary<string, SlotNode> { ["in"] = leaf } };

        var deepRes = BlueprintValidator.Validate(leaf, deepReg);
        Assert.False(deepRes.IsValid);
        Assert.Contains(deepRes.Errors, e => e.Contains("глубина"));
    }

    [Fact]
    public void StatsCalculator_derives_speed_tank_scanner_and_fuel_efficiency_from_slot_materials()
    {
        var baseShip = StarterShipBlueprintFactory.CreateStarterShip();
        var baseStats = EntityStatsCalculator.Default.Calculate(baseShip);

        Assert.Equal(new UInt128(0, 5_000_000), baseStats.TotalMass);
        Assert.True(baseStats.MaxSpeed >= 30 && baseStats.MaxSpeed <= 60);
        Assert.True(baseStats.TankCapacity >= 8_000);
        Assert.Equal(ScannerPhysics.BaseSpeedPermille, ScannerPhysics.ComputeSignalSpeedPermille(baseStats.ScannerSpec));
        Assert.Equal(0L, baseStats.FuelDeltaPermille);

        // Улучшенный корабль: Supercond + AeroGel в двигателе, QuantumLens + Xenium в сканере, увеличенный бак
        var upgraded = new SlotNode
        {
            BlueprintId = BlueprintRegistry.ShipStarterId,
            Children = new Dictionary<string, SlotNode>(StringComparer.Ordinal)
            {
                ["hull"] = baseShip.Children["hull"],
                ["lifesupport"] = baseShip.Children["lifesupport"],
                ["engine"] = new()
                {
                    BlueprintId = BlueprintRegistry.EngineProtiumId,
                    Materials = new Dictionary<string, MaterialFill>
                    {
                        ["chamber"] = new(SubstanceLedgers.Supercond, 700_000),
                        ["insulation"] = new(SubstanceLedgers.AeroGel, 150_000),
                    },
                },
                ["scanner"] = new()
                {
                    BlueprintId = BlueprintRegistry.ScannerModularId,
                    Materials = new Dictionary<string, MaterialFill>
                    {
                        ["logic"] = new(SubstanceLedgers.Circuit, 1_000_000),
                        ["optics"] = new(SubstanceLedgers.QuantumLens, 300_000),
                        ["accelerator"] = new(SubstanceLedgers.Xenium, 200_000),
                    },
                },
                ["tank"] = new()
                {
                    BlueprintId = BlueprintRegistry.TankStandardId,
                    Materials = new Dictionary<string, MaterialFill>
                    {
                        ["shell"] = new(SubstanceLedgers.ArmorPlate, 1_500_000),
                    },
                },
            },
        };

        Assert.True(BlueprintValidator.Validate(upgraded, BlueprintRegistry.Default).IsValid);

        var upStats = EntityStatsCalculator.Default.Calculate(upgraded);
        Assert.True(upStats.MaxSpeed > baseStats.MaxSpeed, "Supercond engine must be faster");
        Assert.True(upStats.TankCapacity > baseStats.TankCapacity, "Larger ArmorPlate tank must hold more fuel");
        Assert.True(
            ScannerPhysics.ComputeSignalSpeedPermille(upStats.ScannerSpec) > ScannerPhysics.BaseSpeedPermille,
            "QuantumLens + Xenium must accelerate scanner pulse");
        Assert.True(upStats.FuelDeltaPermille < 0, "AeroGel insulation must save fuel");
    }
}
