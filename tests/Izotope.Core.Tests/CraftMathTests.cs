using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class CraftMathTests
{
    private static CraftSettings Settings(
        long rate = 100,
        uint speed = 209,
        long coefficient = 500,
        uint fuel = 101,
        uint waste = 216,
        long fuelPerHour = 1) =>
        new(rate, speed, coefficient, fuel, waste, fuelPerHour);

    private static GameProperty Property(params LedgerId[] substances) =>
        new()
        {
            Id = "prop_craft",
            Title = "Производство",
            Reader = "craft.t1",
            Substances = substances,
        };

    private static PropertyChannel Channel(int efficiency, ulong cellsMass = 1000) =>
        new(new UInt128(0, cellsMass), new UInt128(0, cellsMass), efficiency);

    [Fact]
    public void RequiredComponents_sums_mass_by_ledger_and_skips_zero()
    {
        var cells = new BlueprintCellRef[]
        {
            new(1, new LedgerId(101), new UInt128(0, 10)),
            new(2, new LedgerId(101), new UInt128(0, 5)),
            new(3, new LedgerId(209), UInt128.Zero),
            new(4, new LedgerId(109), new UInt128(0, 7)),
        };

        var components = BlueprintRecipeMath.RequiredComponents(cells);

        Assert.Equal(2, components.Count);
        Assert.Equal(new UInt128(0, 15), components[new LedgerId(101)]);
        Assert.Equal(new UInt128(0, 7), components[new LedgerId(109)]);
        Assert.False(components.ContainsKey(new LedgerId(209)));
        Assert.Equal(new UInt128(0, 22), BlueprintRecipeMath.TotalMass(components));
    }

    [Fact]
    public void RequiredComponents_saturates_instead_of_overflowing()
    {
        var cells = new BlueprintCellRef[]
        {
            new(1, new LedgerId(101), UInt128.MaxValue),
            new(2, new LedgerId(101), UInt128.MaxValue),
        };

        var components = BlueprintRecipeMath.RequiredComponents(cells);

        Assert.Equal(UInt128.MaxValue, components[new LedgerId(101)]);
        var total = BlueprintRecipeMath.TotalMass(new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(101)] = UInt128.MaxValue,
            [new LedgerId(109)] = UInt128.MaxValue,
        });
        Assert.Equal(UInt128.MaxValue, total);
    }

    [Fact]
    public void ValidateSpendable_rejects_slag_and_allows_regular_substances()
    {
        Assert.Empty(BlueprintRecipeMath.ValidateSpendable([new LedgerId(101), new LedgerId(107)]));

        var errors = BlueprintRecipeMath.ValidateSpendable([new LedgerId(216), new LedgerId(216)]);
        var error = Assert.Single(errors);
        Assert.Contains("шлак нельзя использовать как материал", error);
    }

    [Fact]
    public void ValidateExact_requires_same_components()
    {
        var expected = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(101)] = new UInt128(0, 10),
            [new LedgerId(109)] = new UInt128(0, 5),
        };

        Assert.Empty(BlueprintRecipeMath.ValidateExact(expected, new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(101)] = new UInt128(0, 10),
            [new LedgerId(109)] = new UInt128(0, 5),
        }));

        var errors = BlueprintRecipeMath.ValidateExact(expected, new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(101)] = new UInt128(0, 9),
            [new LedgerId(109)] = new UInt128(0, 6),
            [new LedgerId(209)] = new UInt128(0, 1),
        });

        Assert.Contains(errors, error => error.Contains("Не хватает вещества"));
        Assert.Contains(errors, error => error.Contains("нужно ровно"));
        Assert.Contains(errors, error => error.Contains("нет в чертеже"));
    }

    [Fact]
    public void SpeedSubstanceSharePermille_is_zero_without_feeding_cells()
    {
        var property = Property(new LedgerId(209), new LedgerId(109));

        Assert.Equal(0, CraftMath.SpeedSubstanceSharePermille(209, [], property));
        Assert.Equal(
            0,
            CraftMath.SpeedSubstanceSharePermille(
                209,
                [new MaterialFill(new LedgerId(102), new UInt128(0, 1000))],
                property));

        var withoutSpeed = Property(new LedgerId(102));
        Assert.Equal(
            0,
            CraftMath.SpeedSubstanceSharePermille(
                209,
                [
                    new MaterialFill(new LedgerId(209), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(109), new UInt128(0, 500)),
                ],
                withoutSpeed));
    }

    [Fact]
    public void SpeedSubstanceSharePermille_counts_only_feeding_cells()
    {
        var property = Property(new LedgerId(209), new LedgerId(109));

        Assert.Equal(
            1000,
            CraftMath.SpeedSubstanceSharePermille(
                209,
                [new MaterialFill(new LedgerId(209), new UInt128(0, 1000))],
                property));

        Assert.Equal(
            500,
            CraftMath.SpeedSubstanceSharePermille(
                209,
                [
                    new MaterialFill(new LedgerId(209), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(109), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(102), new UInt128(0, 9000)),
                ],
                property));
    }

    [Fact]
    public void SpeedSubstanceSharePermille_handles_huge_masses_without_overflow()
    {
        var property = Property(new LedgerId(209), new LedgerId(109));
        var half = UInt128.MaxValue / 2;

        Assert.Equal(
            1000,
            CraftMath.SpeedSubstanceSharePermille(
                209,
                [new MaterialFill(new LedgerId(209), UInt128.MaxValue)],
                property));

        var share = CraftMath.SpeedSubstanceSharePermille(
            209,
            [
                new MaterialFill(new LedgerId(209), half),
                new MaterialFill(new LedgerId(109), half),
            ],
            property);
        Assert.InRange(share, 499, 500);
    }

    [Fact]
    public void SpeedFactorPermille_interpolates_clamps_and_saturates()
    {
        var coefficient1000 = Settings(coefficient: 1000);
        Assert.Equal(1000, CraftMath.SpeedFactorPermille(coefficient1000, 0));
        Assert.Equal(1500, CraftMath.SpeedFactorPermille(coefficient1000, 500));
        Assert.Equal(2000, CraftMath.SpeedFactorPermille(coefficient1000, 1000));
        Assert.Equal(1000, CraftMath.SpeedFactorPermille(coefficient1000, -100));
        Assert.Equal(2000, CraftMath.SpeedFactorPermille(coefficient1000, 5000));

        var coefficient500 = Settings(coefficient: 500);
        Assert.Equal(1500, CraftMath.SpeedFactorPermille(coefficient500, 1000));

        var negative = Settings(coefficient: -100);
        Assert.Equal(1000, CraftMath.SpeedFactorPermille(negative, 1000));

        var huge = Settings(coefficient: long.MaxValue);
        Assert.Equal(long.MaxValue, CraftMath.SpeedFactorPermille(huge, 1000));
    }

    [Fact]
    public void ProgressStep_is_zero_without_channel_efficiency_or_rate()
    {
        var settings = Settings(rate: 100);
        var full = Channel(1000);

        Assert.Equal(UInt128.Zero, CraftMath.ProgressStep(settings, PropertyChannel.Empty, 0));
        Assert.Equal(UInt128.Zero, CraftMath.ProgressStep(settings, Channel(0), 0));
        Assert.Equal(UInt128.Zero, CraftMath.ProgressStep(Settings(rate: 0), full, 1000));
        Assert.Equal(
            UInt128.Zero,
            CraftMath.ProgressStep(settings, new PropertyChannel(UInt128.Zero, UInt128.Zero, 1000), 0));
        Assert.Equal(0, CraftMath.EffectiveRatePerHour(Settings(rate: 0), full, 1000));
    }

    [Fact]
    public void ProgressStep_applies_efficiency_and_speed_factor_with_floor()
    {
        var baseSettings = Settings(rate: 100, coefficient: 500);
        Assert.Equal(new UInt128(0, 100), CraftMath.ProgressStep(baseSettings, Channel(1000), 0));
        Assert.Equal(new UInt128(0, 50), CraftMath.ProgressStep(baseSettings, Channel(500), 0));
        Assert.Equal(new UInt128(0, 150), CraftMath.ProgressStep(baseSettings, Channel(1000), 1000));

        var doubleSettings = Settings(rate: 100, coefficient: 1000);
        Assert.Equal(new UInt128(0, 200), CraftMath.ProgressStep(doubleSettings, Channel(1000), 1000));
        Assert.Equal(200, CraftMath.EffectiveRatePerHour(doubleSettings, Channel(1000), 1000));

        Assert.Equal(new UInt128(0, 33), CraftMath.ProgressStep(Settings(rate: 100), Channel(333), 0));
        Assert.Equal(new UInt128(0, 116), CraftMath.ProgressStep(Settings(rate: 100), Channel(1000), 333));
    }

    [Fact]
    public void ProgressStep_saturates_for_huge_values()
    {
        var settings = Settings(rate: long.MaxValue, coefficient: long.MaxValue);
        var channel = new PropertyChannel(UInt128.MaxValue, UInt128.MaxValue, int.MaxValue);

        Assert.Equal(UInt128.MaxValue, CraftMath.ProgressStep(settings, channel, 1000));
        Assert.Equal(long.MaxValue, CraftMath.EffectiveRatePerHour(settings, channel, 1000));
    }

    [Fact]
    public void RemainingMass_and_EstimatedTicks_round_up()
    {
        Assert.Equal(new UInt128(0, 7), CraftMath.RemainingMass(new UInt128(0, 10), new UInt128(0, 3)));
        Assert.Equal(UInt128.Zero, CraftMath.RemainingMass(new UInt128(0, 10), new UInt128(0, 10)));
        Assert.Equal(UInt128.Zero, CraftMath.RemainingMass(new UInt128(0, 10), new UInt128(0, 12)));

        Assert.Equal(0, CraftMath.EstimatedTicks(new UInt128(0, 10), UInt128.Zero));
        Assert.Equal(0, CraftMath.EstimatedTicks(UInt128.Zero, new UInt128(0, 3)));
        Assert.Equal(4, CraftMath.EstimatedTicks(new UInt128(0, 10), new UInt128(0, 3)));
        Assert.Equal(3, CraftMath.EstimatedTicks(new UInt128(0, 9), new UInt128(0, 3)));
        Assert.Equal(long.MaxValue, CraftMath.EstimatedTicks(UInt128.MaxValue, UInt128.One));
    }

    [Fact]
    public void CanBurnFuel_and_ShouldAccrue_follow_rules()
    {
        Assert.True(CraftMath.CanBurnFuel(UInt128.Zero, 0));
        Assert.True(CraftMath.CanBurnFuel(UInt128.Zero, -5));
        Assert.False(CraftMath.CanBurnFuel(new UInt128(0, 4), 5));
        Assert.True(CraftMath.CanBurnFuel(new UInt128(0, 5), 5));

        Assert.True(CraftMath.ShouldAccrue(-1, 0));
        Assert.False(CraftMath.ShouldAccrue(0, 0));
        Assert.False(CraftMath.ShouldAccrue(5, 4));
        Assert.True(CraftMath.ShouldAccrue(4, 5));
    }

    [Fact]
    public void RollCells_fixes_mass_and_rolls_random_deterministically()
    {
        var spec = new RandomSpec
        {
            Rule = "range",
            Min = new UInt128(0, 10),
            Max = new UInt128(0, 20),
            Step = UInt128.One,
        };
        var nodes = new[]
        {
            new BlueprintGraphNode
            {
                Id = 1,
                Label = "fix",
                LedgerId = 101,
                Mass = new UInt128(0, 5),
                RandomMass = spec,
            },
            new BlueprintGraphNode
            {
                Id = 2,
                Label = "random",
                LedgerId = 109,
                Mass = UInt128.Zero,
                RandomMass = spec,
            },
            new BlueprintGraphNode
            {
                Id = 3,
                Label = "empty",
                LedgerId = 209,
                Mass = UInt128.Zero,
            },
        };

        var first = CraftMath.RollCells(nodes, "bp_lab_test", 42, 7);
        var second = CraftMath.RollCells(nodes, "bp_lab_test", 42, 7);

        Assert.Equal(first, second);
        Assert.Equal(2, first.Count);
        Assert.Equal(1, first[0].Id);
        Assert.Equal(new LedgerId(101), first[0].LedgerId);
        Assert.Equal(new UInt128(0, 5), first[0].Mass);
        Assert.Equal(2, first[1].Id);
        Assert.Equal(new LedgerId(109), first[1].LedgerId);
        Assert.InRange(first[1].Mass, new UInt128(0, 10), new UInt128(0, 20));

        var expectedSeed = RandomSeed.FromText("bp_lab_test", 42, 7, 2);
        Assert.Equal(Randomizer.Roll(spec, expectedSeed), first[1].Mass);
    }
}
