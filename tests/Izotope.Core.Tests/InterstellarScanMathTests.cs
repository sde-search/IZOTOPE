using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public sealed class InterstellarScanMathTests
{
    private static UInt128 Mass(ulong value) => new(0, value);

    [Fact]
    public void Linear_focus_range_table_at_useful_mass_one()
    {
        var settings = InterstellarScanSettings.From(null, Mass(1));

        Assert.Equal(200_000, InterstellarScanMath.ComputeBeamRange(settings, 360));
        Assert.Equal(600_000, InterstellarScanMath.ComputeBeamRange(settings, 120));
        Assert.Equal(1_600_000, InterstellarScanMath.ComputeBeamRange(settings, 45));
        Assert.Equal(4_800_000, InterstellarScanMath.ComputeBeamRange(settings, 15));
        Assert.Equal(5_200_000, InterstellarScanMath.ComputeBeamRange(settings, 10));
        Assert.Equal(5_200_000, InterstellarScanMath.ComputeBeamRange(settings, 1));
    }

    [Fact]
    public void Linear_focus_matches_scanner_power_law_and_caps_at_max()
    {
        Assert.Equal(1_000, InterstellarScanMath.ComputeBeamRange(1_000, 36_000, 360));
        Assert.Equal(3_000, InterstellarScanMath.ComputeBeamRange(1_000, 36_000, 120));
        Assert.Equal(8_000, InterstellarScanMath.ComputeBeamRange(1_000, 36_000, 45));
        Assert.Equal(24_000, InterstellarScanMath.ComputeBeamRange(1_000, 36_000, 15));
        Assert.Equal(36_000, InterstellarScanMath.ComputeBeamRange(1_000, 36_000, 10));
        Assert.Equal(0, InterstellarScanMath.ComputeBeamRange(0, 36_000, 15));
        Assert.Equal(0, InterstellarScanMath.ComputeBeamRange(1_000, 0, 15));
    }

    [Theory]
    [InlineData(1, 200_000, 5_200_000)]
    [InlineData(2, 250_000, 5_600_000)]
    [InlineData(3, 300_000, 6_000_000)]
    [InlineData(4, 350_000, 6_400_000)]
    [InlineData(5, 400_000, 6_800_000)]
    [InlineData(20, 400_000, 7_000_000)]
    public void Useful_mass_scales_base_and_max_beam_with_caps(
        ulong mass, long expectedBase, long expectedMaxBeam)
    {
        var settings = InterstellarScanSettings.From(null, Mass(mass));

        Assert.Equal(expectedBase, settings.BaseRange360);
        Assert.Equal(expectedMaxBeam, settings.MaxBeamRange);
    }

    [Fact]
    public void Zero_useful_mass_has_no_range_but_keeps_speed_and_multiplier()
    {
        var settings = InterstellarScanSettings.From(null, UInt128.Zero);

        Assert.Equal(0, settings.BaseRange360);
        Assert.Equal(0, settings.MaxBeamRange);
        Assert.Equal(30_000, settings.WaveSpeedUnitsPerSec);
        Assert.Equal(2, settings.PulseCostMultiplier);
        Assert.Equal(0, InterstellarScanMath.ComputeBeamRange(settings, 360));
        Assert.Equal(0, InterstellarScanMath.ComputeBeamRange(settings, 15));
    }

    [Fact]
    public void Interstellar_pulse_cost_is_twice_regular_and_configurable()
    {
        var settings = InterstellarScanSettings.Default;

        Assert.Equal(Mass(200), InterstellarScanMath.ComputePulseCost(Mass(100), 2));
        Assert.Equal(Mass(300), InterstellarScanMath.ComputePulseCost(Mass(100), 3));
        Assert.Equal(Mass(200), InterstellarScanMath.ComputePulseCost(settings, Mass(100)));
        Assert.Equal(UInt128.Zero, InterstellarScanMath.ComputePulseCost(Mass(100), 0));
        Assert.Equal(UInt128.Zero, InterstellarScanMath.ComputePulseCost(UInt128.Zero, 2));
    }

    [Fact]
    public void Default_wave_speed_is_30000_per_sec_and_108000000_per_hour()
    {
        var settings = InterstellarScanSettings.Default;

        Assert.Equal(30_000, settings.WaveSpeedUnitsPerSec);
        Assert.Equal(108_000_000, settings.WaveSpeedPerHour);
        Assert.Equal(108_000_000, InterstellarScanMath.WaveSpeedPerHour(settings));
    }

    [Fact]
    public void Parameters_override_defaults_and_validate_non_negative()
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["base_range_360"] = "500000",
            ["max_beam_range"] = "3000000",
            ["wave_speed_per_sec"] = "40000",
            ["pulse_cost_multiplier"] = "3",
        };
        var settings = InterstellarScanSettings.From(parameters, Mass(1));

        Assert.Equal(500_000, settings.BaseRange360);
        Assert.Equal(3_000_000, settings.MaxBeamRange);
        Assert.Equal(500_000, InterstellarScanMath.ComputeBeamRange(settings, 360));
        Assert.Equal(1_500_000, InterstellarScanMath.ComputeBeamRange(settings, 120));
        Assert.Equal(3_000_000, InterstellarScanMath.ComputeBeamRange(settings, 45));
        Assert.Equal(40_000, settings.WaveSpeedUnitsPerSec);
        Assert.Equal(3, settings.PulseCostMultiplier);
        Assert.Equal(144_000_000, settings.WaveSpeedPerHour);

        var invalid = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["pulse_cost_multiplier"] = "-1",
            ["wave_speed_per_sec"] = "oops",
        };
        Assert.Equal(2, InterstellarScanSettings.Validate(invalid).Count);
    }

    [Fact]
    public void Invalid_parameter_values_fall_back_to_safe_defaults()
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["base_range_360"] = "oops",
            ["max_beam_range"] = "-5",
            ["pulse_cost_multiplier"] = "-2",
        };
        var settings = InterstellarScanSettings.From(parameters, Mass(1));

        Assert.Equal(200_000, settings.BaseRange360);
        Assert.Equal(5_200_000, settings.MaxBeamRange);
        Assert.Equal(2, settings.PulseCostMultiplier);
    }
}
