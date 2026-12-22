using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Server.Features.Mechanics.Fuel;

namespace Izotope.Server.Tests;

public class FuelMechanicTests
{
    [Fact]
    public void Defaults_match_physics()
    {
        var settings = FuelSettings.Default;

        Assert.Equal(FuelPhysics.BaseFlightBurnPerHour, settings.BurnPerHour);
        Assert.Equal(30UL, settings.ReceivePenaltyPermille);
        Assert.Equal(FuelPhysics.IdleHarvestSilencePerHour, settings.HarvestSilence);
        Assert.Equal(FuelPhysics.IdleHarvestActiveAntennaPerHour, settings.HarvestActive);
        Assert.Equal(FuelPhysics.BasePulseFuelCost, settings.PulseCost);
        Assert.Equal(SubstanceLedgers.Protium.Value, settings.BurnSubstance);
        Assert.Equal(SubstanceLedgers.Slag.Value, settings.WasteSubstance);
        Assert.Equal(SubstanceLedgers.CoronaPlasma.Value, settings.HarvestSubstance);
        Assert.Equal(0, settings.HarvestRadius);
        Assert.Equal("total", settings.MassMode);
        Assert.Equal(0UL, settings.ReferenceMass);
    }

    [Fact]
    public void WithDryMass_scales_burn_from_dry_mass()
    {
        var settings = FuelSettings.Default.WithDryMass(new UInt128(0, 5_000_000));
        Assert.Equal(5_000_000UL, settings.ReferenceMass);

        var dry = FuelMath.ComputeFlightBurn(
            settings, "silence", null,
            mass: new UInt128(0, 5_000_000),
            totalMass: new UInt128(0, 5_000_000),
            cargoMass: UInt128.Zero);
        Assert.Equal(new UInt128(0, 410), dry.FuelToBurn);

        var heavy = FuelMath.ComputeFlightBurn(
            settings, "silence", null,
            mass: new UInt128(0, 10_000_000),
            totalMass: new UInt128(0, 10_000_000),
            cargoMass: UInt128.Zero);
        Assert.Equal(new UInt128(0, 820), heavy.FuelToBurn);

        var explicitReference = (FuelSettings.Default with { MassMode = "total", ReferenceMass = 112 })
            .WithDryMass(new UInt128(0, 5_000_000));
        Assert.Equal(112UL, explicitReference.ReferenceMass);
    }

    [Fact]
    public void Numbers_override_defaults()
    {
        var settings = FuelSettings.From(new Dictionary<string, string>
        {
            ["burn_per_hour"] = "500",
            ["receive_penalty_permille"] = "50",
            ["harvest_silence"] = "700",
            ["harvest_active"] = "80",
            ["pulse_cost"] = "120",
            ["burn_substance"] = "101",
            ["waste_substance"] = "216",
            ["harvest_substance"] = "302",
            ["harvest_radius"] = "5000",
        });

        Assert.Equal(500UL, settings.BurnPerHour);
        Assert.Equal(50UL, settings.ReceivePenaltyPermille);
        Assert.Equal(700UL, settings.HarvestSilence);
        Assert.Equal(80UL, settings.HarvestActive);
        Assert.Equal(120UL, settings.PulseCost);
        Assert.Equal(5000, settings.HarvestRadius);
    }

    [Fact]
    public void Invalid_and_negative_values_fall_back_to_defaults()
    {
        var settings = FuelSettings.From(new Dictionary<string, string>
        {
            ["burn_per_hour"] = "-5",
            ["harvest_radius"] = "-1",
            ["burn_substance"] = "9999",
            ["waste_substance"] = "not-a-ledger",
        });

        Assert.Equal(FuelPhysics.BaseFlightBurnPerHour, settings.BurnPerHour);
        Assert.Equal(0, settings.HarvestRadius);
        Assert.Equal(SubstanceLedgers.Protium.Value, settings.BurnSubstance);
        Assert.Equal(SubstanceLedgers.Slag.Value, settings.WasteSubstance);
    }

    [Fact]
    public void Random_burn_is_stable_for_seed()
    {
        var random = """{"rule":"range","min":"300","max":"900","step":"10"}""";
        var parameters = new Dictionary<string, string> { ["burn_per_hour"] = random };

        var first = FuelSettings.From(parameters, Randomizer.Default, 7);
        var again = FuelSettings.From(parameters, Randomizer.Default, 7);

        Assert.Equal(first.BurnPerHour, again.BurnPerHour);
        Assert.InRange(first.BurnPerHour, 300UL, 900UL);
    }

    [Fact]
    public void Flight_burn_adds_receive_penalty_and_entropy()
    {
        var settings = FuelSettings.Default;

        var plain = FuelMath.ComputeFlightBurn(settings, "silence");
        Assert.Equal(new UInt128(0, 410), plain.FuelToBurn);
        Assert.Equal(UInt128.Zero, plain.EntropyRemainder);

        var receive = FuelMath.ComputeFlightBurn(settings, "receive");
        Assert.Equal(new UInt128(0, 422), receive.FuelToBurn);
        Assert.Equal(new UInt128(0, 300), receive.EntropyRemainder);
        Assert.Equal(receive.FuelToBurn, receive.SlagProduced);
    }

    [Fact]
    public void Idle_harvest_is_capped_by_tank_and_five_times_base()
    {
        var settings = FuelSettings.Default;
        var near = new UInt128(0, 400_000_000); // 20 000 ед. -> 1000‰

        Assert.Equal(new UInt128(0, 4_200),
            FuelMath.ComputeIdleHarvest(settings, UInt128.Zero, new UInt128(0, 10_000), "silence", near));
        Assert.Equal(new UInt128(0, 500),
            FuelMath.ComputeIdleHarvest(settings, UInt128.Zero, new UInt128(0, 10_000), "receive", near));
        Assert.Equal(new UInt128(0, 50),
            FuelMath.ComputeIdleHarvest(settings, new UInt128(0, 9_950), new UInt128(0, 10_000), "silence", near));
        Assert.Equal(UInt128.Zero,
            FuelMath.ComputeIdleHarvest(settings, new UInt128(0, 10_000), new UInt128(0, 10_000), "silence", near));
    }

    [Fact]
    public void Idle_harvest_depends_on_distance_to_star()
    {
        var settings = FuelSettings.Default;

        Assert.Equal(1_000, FuelMath.HarvestDistanceFactorPermille(UInt128.Zero));
        Assert.Equal(1_000, FuelMath.HarvestDistanceFactorPermille(new UInt128(0, 400_000_000)));
        Assert.Equal(250, FuelMath.HarvestDistanceFactorPermille(new UInt128(0, 1_600_000_000)));
        Assert.Equal(50, FuelMath.HarvestDistanceFactorPermille(new UInt128(0, 400_000_000_000_000)));

        var near = FuelMath.ComputeIdleHarvest(
            settings, UInt128.Zero, new UInt128(0, 50_000), "silence", new UInt128(0, 400_000_000));
        var far = FuelMath.ComputeIdleHarvest(
            settings, UInt128.Zero, new UInt128(0, 50_000), "silence", new UInt128(0, 1_600_000_000));
        var voidFar = FuelMath.ComputeIdleHarvest(
            settings, UInt128.Zero, new UInt128(0, 50_000), "silence", new UInt128(0, 400_000_000_000_000));
        Assert.Equal(new UInt128(0, 4_200), near);
        Assert.Equal(new UInt128(0, 1_050), far);
        Assert.Equal(new UInt128(0, 210), voidFar);
        Assert.True(near > far && far > voidFar);
    }

    [Fact]
    public void Pulse_cost_comes_from_settings()
    {
        Assert.Equal(new UInt128(0, 100), FuelMath.PulseCost(FuelSettings.Default));
        Assert.Equal(new UInt128(0, 120), FuelMath.PulseCost(FuelSettings.Default with { PulseCost = 120 }));
    }

    [Fact]
    public void Harvest_radius_limits_distance()
    {
        var unlimited = FuelSettings.Default;
        Assert.True(FuelMath.WithinHarvestRadius(unlimited, 999_999_999));

        var limited = FuelSettings.Default with { HarvestRadius = 100 };
        Assert.True(FuelMath.WithinHarvestRadius(limited, 10_000));
        Assert.False(FuelMath.WithinHarvestRadius(limited, 10_001));
    }


    [Fact]
    public void Economy_modifier_changes_burn_and_stacks()
    {
        var settings = FuelSettings.Default;

        var saving = FuelMath.ComputeFlightBurn(
            settings, "silence", [new PermilleFuelModifier(-200)]);
        Assert.Equal(new UInt128(0, 328), saving.FuelToBurn);

        var overspend = FuelMath.ComputeFlightBurn(
            settings, "silence", [new PermilleFuelModifier(50)]);
        Assert.Equal(new UInt128(0, 430), overspend.FuelToBurn);

        var stacked = FuelMath.ComputeFlightBurn(
            settings, "silence", [new PermilleFuelModifier(-200), new PermilleFuelModifier(-100)]);
        Assert.Equal(new UInt128(0, 287), stacked.FuelToBurn);
    }

    [Fact]
    public void Mass_mode_off_keeps_previous_burn()
    {
        var settings = FuelSettings.Default with { MassMode = "off" };

        var burn = FuelMath.ComputeFlightBurn(
            settings, "silence", null,
            mass: new UInt128(0, 224),
            totalMass: new UInt128(0, 224),
            cargoMass: UInt128.Zero);

        Assert.Equal(new UInt128(0, 410), burn.FuelToBurn);
    }

    [Fact]
    public void Total_mass_scales_burn_by_ratio()
    {
        var settings = FuelSettings.Default with
        {
            MassMode = "total",
            ReferenceMass = 112,
            Curve = "ratio",
        };

        var burn = FuelMath.ComputeFlightBurn(
            settings, "silence", null,
            mass: new UInt128(0, 224),
            totalMass: new UInt128(0, 224),
            cargoMass: UInt128.Zero);

        Assert.Equal(new UInt128(0, 820), burn.FuelToBurn);
    }

    [Fact]
    public void Cargo_penalty_adds_from_cargo_share()
    {
        var settings = FuelSettings.Default with
        {
            MassMode = "cargo",
            ReferenceMass = 1000,
            Curve = "ratio",
            CargoPenaltyPermille = 500,
        };

        var burn = FuelMath.ComputeFlightBurn(
            settings, "silence", null,
            mass: new UInt128(0, 1000),
            totalMass: new UInt128(0, 1000),
            cargoMass: new UInt128(0, 200));

        Assert.Equal(new UInt128(0, 451), burn.FuelToBurn);
    }

    [Fact]
    public void Zero_total_mass_does_not_divide_by_zero()
    {
        var settings = FuelSettings.Default with
        {
            MassMode = "total",
            ReferenceMass = 112,
            Curve = "ratio",
            CargoPenaltyPermille = 500,
        };

        var burn = FuelMath.ComputeFlightBurn(
            settings, "silence", null,
            mass: new UInt128(0, 224),
            totalMass: UInt128.Zero,
            cargoMass: UInt128.Zero);

        Assert.Equal(new UInt128(0, 820), burn.FuelToBurn);
    }

    [Fact]
    public void Sqrt_curve_is_sublinear()
    {
        var factor = FuelMath.MassFactorPermille(
            new UInt128(0, 400), 100, "sqrt");

        Assert.Equal(new UInt128(0, 2000), factor);
    }

    [Fact]
    public void Economy_mechanic_evaluates_delta_and_is_registered()
    {
        var mechanic = new FuelEconomyMechanic();
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["delta_permille"] = "-200",
            },
            Traits = MaterialTraitRegistry.Default,
        };

        Assert.Equal("fuel.economy", mechanic.Key);
        Assert.Equal(-200, mechanic.Evaluate(context).Value);
        Assert.Equal("‰", mechanic.Evaluate(context).Unit);
    }

    [Fact]
    public void Mechanic_evaluates_burn_and_is_registered()
    {
        var mechanic = new FuelMechanic();
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["burn_per_hour"] = "500",
            },
            Traits = Izotope.Core.Blueprints.MaterialTraitRegistry.Default,
        };

        Assert.Equal("fuel", mechanic.Key);
        Assert.Equal(500, mechanic.Evaluate(context).Value);
        Assert.Equal("квант/ч", mechanic.Evaluate(context).Unit);
    }
}
