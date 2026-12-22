using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class SpeedMathTests
{
    private static SpeedSettings Settings(
        long baseValue = 42,
        long min = 1,
        long max = 420,
        long referenceMass = 1000,
        string massMode = "total",
        string curve = "ratio",
        long usefulFactor = 1000,
        long cargoPenalty = 0) =>
        new(baseValue, min, max, referenceMass, massMode, curve, usefulFactor, cargoPenalty);

    [Fact]
    public void Ratio_depends_on_useful_mass_and_total_mass()
    {
        Assert.Equal(42, SpeedMath.Compute(Settings(), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero));
        Assert.Equal(21, SpeedMath.Compute(Settings(), Mass(1000), Mass(2000), Mass(2000), UInt128.Zero));
        Assert.Equal(21, SpeedMath.Compute(Settings(usefulFactor: 500), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero));
    }

    [Fact]
    public void Amount_and_sqrt_curves_are_integer()
    {
        Assert.Equal(21, SpeedMath.Compute(
            Settings(curve: "amount"), Mass(500), Mass(9999), Mass(9999), UInt128.Zero));
        Assert.Equal(42, SpeedMath.Compute(
            Settings(curve: "sqrt", max: 1000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero));
    }

    [Fact]
    public void Cargo_penalty_reduces_speed()
    {
        Assert.Equal(50, SpeedMath.Compute(
            Settings(baseValue: 100, max: 1000, cargoPenalty: 1000),
            Mass(1000), Mass(1000), Mass(1000), Mass(500)));
    }

    [Fact]
    public void Cargo_penalty_is_share_of_total_mass_not_reference_mass()
    {
        var settings = Settings(baseValue: 42, max: 1000, referenceMass: 999_999, cargoPenalty: 200);
        var speed = SpeedMath.Compute(
            settings,
            Mass(543_500),
            Mass(5_280_000),
            Mass(5_280_000),
            Mass(284_428));

        Assert.True(speed > 1);
        Assert.Equal(3, speed);
    }

    [Fact]
    public void Ratio_ignores_reference_mass_but_amount_and_sqrt_use_it()
    {
        var ratioLow = SpeedMath.Compute(
            Settings(referenceMass: 1000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero);
        var ratioHigh = SpeedMath.Compute(
            Settings(referenceMass: 100_000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero);
        Assert.Equal(ratioLow, ratioHigh);

        var amountLow = SpeedMath.Compute(
            Settings(curve: "amount", referenceMass: 1000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero);
        var amountHigh = SpeedMath.Compute(
            Settings(curve: "amount", referenceMass: 10_000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero);
        Assert.NotEqual(amountLow, amountHigh);

        var sqrtLow = SpeedMath.Compute(
            Settings(curve: "sqrt", referenceMass: 1000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero);
        var sqrtHigh = SpeedMath.Compute(
            Settings(curve: "sqrt", referenceMass: 10_000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero);
        Assert.NotEqual(sqrtLow, sqrtHigh);
    }

    [Fact]
    public void Clamps_and_zero_without_coverage()
    {
        Assert.Equal(1, SpeedMath.Compute(Settings(baseValue: 0), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero));
        Assert.Equal(420, SpeedMath.Compute(Settings(baseValue: 1000), Mass(1000), Mass(1000), Mass(1000), UInt128.Zero));
        Assert.Equal(0, SpeedMath.Compute(Settings(), UInt128.Zero, Mass(1000), Mass(1000), UInt128.Zero));
        Assert.Equal(0, SpeedMath.Compute(Settings(), Mass(1000), UInt128.Zero, UInt128.Zero, UInt128.Zero));
    }

    [Fact]
    public void Calculator_endpoint_uses_the_same_formula()
    {
        var request = new SpeedCalcRequest
        {
            Params = new Dictionary<string, string> { ["base"] = "42" },
            UsefulMass = JsonSerializer.SerializeToElement("1000"),
            Mass = JsonSerializer.SerializeToElement("2000"),
            CargoMass = JsonSerializer.SerializeToElement("0"),
        };

        Assert.True(SpeedCalcEndpoint.TryCompute(request, out var speed, out var error));
        Assert.Null(error);
        Assert.Equal(21, speed);
    }

    [Fact]
    public void ShipStats_uses_property_and_mass_modes()
    {
        var property = SpeedProperty("total");
        var node = Node();
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = Mass(2000),
        };
        var tank = Mass(500);

        Assert.Equal(21, ShipStatsProvider.ComputeMaxSpeed([property], node, balances, tank));
        Assert.Equal(42, ShipStatsProvider.ComputeMaxSpeed(
            [SpeedProperty("dry")], node, balances, tank));
        Assert.Equal(28, ShipStatsProvider.ComputeMaxSpeed(
            [SpeedProperty("withoutCargo")], node, balances, tank));
        Assert.Null(ShipStatsProvider.ComputeMaxSpeed([], node, balances, tank));
    }

    [Fact]
    public void ShipStats_uses_ISpeedLaw_from_registry_not_only_speed_key()
    {
        var warp = SpeedProperty("total").With("Скорость", [SubstanceLedgers.Protium], "speed.warp");
        var registry = new MechanicRegistry([new SpeedMechanic(), new WarpSpeedLaw()]);
        var node = Node();
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = Mass(2000),
        };

        Assert.Equal(21, ShipStatsProvider.ComputeMaxSpeed(
            [warp], node, balances, Mass(500), mechanics: registry));
        Assert.Null(ShipStatsProvider.ComputeMaxSpeed(
            [warp], node, balances, Mass(500), mechanics: new MechanicRegistry([new SpeedMechanic()])));
        Assert.NotNull(ShipStatsProvider.SpeedPropertyOf([warp], registry));
    }

    private sealed class WarpSpeedLaw : ISpeedLaw
    {
        public string Key => "speed.warp";
        public string Title => "варп";
        public string Description => "тест";
        public IReadOnlyList<MechanicParameter> Parameters => [];
        public MechanicResult Evaluate(MechanicContext context) => MechanicResult.Number(1, SpeedMechanic.Unit);
    }

    private static GameProperty SpeedProperty(string massMode) => new()
    {
        Id = "prop_speed",
        Title = "Скорость",
        Reader = "speed",
        Substances = [SubstanceLedgers.Protium],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["base"] = "42",
            ["min"] = "1",
            ["max"] = "420",
            ["reference_mass"] = "1000",
            ["mass_mode"] = massMode,
            ["curve"] = "ratio",
        },
    };

    private static SlotNode Node() => new()
    {
        BlueprintId = "bp_test",
        Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
        {
            ["n1"] = new(SubstanceLedgers.Protium, Mass(1000)),
        },
    };

    private static UInt128 Mass(ulong value) => new(0, value);
}
