using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class CargoHoldTests
{
    [Fact]
    public void Container_shell_is_anchor_and_cargo_has_no_ceiling()
    {
        var def = BlueprintRegistry.Default.Get(ContainerBlueprint.Id);
        Assert.NotNull(def);
        Assert.Equal(EntityTemplates.Container, def.ResultTemplate);
        Assert.Equal("Container", def.Category);

        var shell = Assert.Single(def.Slots, s => s.SlotId == "shell");
        Assert.Equal([SubstanceLedgers.Anchor], shell.AllowedLedgers);

        var cargo = Assert.Single(def.Slots, s => s.SlotId == "cargo");
        Assert.Empty(cargo.AllowedLedgers);
        Assert.Equal(UInt128.MaxValue, cargo.MaxMass);
        Assert.False(cargo.Required);
    }

    [Fact]
    public void Container_accepts_any_cargo_and_rejects_a_non_anchor_shell()
    {
        var ok = new SlotNode
        {
            BlueprintId = ContainerBlueprint.Id,
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["shell"] = new(SubstanceLedgers.Anchor, 1_000),
                ["cargo"] = new(SubstanceLedgers.Slag, UInt128.MaxValue),
            },
        };
        Assert.True(BlueprintValidator.Validate(ok, BlueprintRegistry.Default).IsValid);

        var wrongShell = new SlotNode
        {
            BlueprintId = ContainerBlueprint.Id,
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["shell"] = new(SubstanceLedgers.Bullder, 1_000),
            },
        };
        Assert.False(BlueprintValidator.Validate(wrongShell, BlueprintRegistry.Default).IsValid);
    }

    [Fact]
    public void Starter_hull_capacity_follows_bullder_density_and_decay()
    {
        var ship = StarterShipBlueprintFactory.CreateStarterShip();
        var capacity = CargoHoldMath.Capacity(ship, MaterialTraitRegistry.Baseline);
        var bullder = MaterialTraitRegistry.Baseline.GetTraits(SubstanceLedgers.Bullder);
        var open = (UInt128)(ulong)((1000 - bullder.Density) * (1000 - bullder.DecayPower) / 1000);
        var expected = 2_500_000UL * open / 1000;

        Assert.Equal(expected, capacity);
        Assert.Equal(new UInt128(0, 590_000), capacity);
    }

    [Fact]
    public void Pure_anchor_hull_has_no_hold()
    {
        var ship = new SlotNode
        {
            BlueprintId = BlueprintRegistry.ShipStarterId,
            Children = new Dictionary<string, SlotNode>(StringComparer.Ordinal)
            {
                ["hull"] = new()
                {
                    BlueprintId = BlueprintRegistry.HullStandardId,
                    Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                    {
                        ["frame"] = new(SubstanceLedgers.Anchor, 1_000_000),
                    },
                },
            },
        };

        Assert.Equal(UInt128.Zero, CargoHoldMath.Capacity(ship, MaterialTraitRegistry.Baseline));
    }

    [Fact]
    public void Partition_keeps_every_quantum()
    {
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Bullder] = 3_500_000,
            [SubstanceLedgers.Circuit] = 1_000_000,
            [SubstanceLedgers.Vita] = 500_000,
            [SubstanceLedgers.Protium] = 12_000,
            [SubstanceLedgers.Slag] = 410,
        };
        var installed = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Bullder] = 3_500_000,
            [SubstanceLedgers.Circuit] = 1_000_000,
            [SubstanceLedgers.Vita] = 500_000,
        };

        var stacks = CargoBook.Stacks(balances, installed, fuelProtium: 10_000);
        var used = CargoBook.Used(stacks);

        Assert.Equal(2_410UL, (ulong)used);
        Assert.Contains(stacks, s => s.Ledger == SubstanceLedgers.Slag && s.Amount == 410);
        Assert.Contains(stacks, s => s.Ledger == SubstanceLedgers.Protium && s.Amount == 2_000);

        UInt128 reconstructed = used + 10_000;
        foreach (var mass in installed.Values)
            reconstructed += mass;
        UInt128 total = UInt128.Zero;
        foreach (var mass in balances.Values)
            total += mass;
        Assert.Equal(total, reconstructed);
    }
}
