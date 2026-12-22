using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public sealed class InterstellarScanMathTests
{
    private static UInt128 Mass(ulong value) => new(0, value);

    [Fact]
    public void Sqrt_focus_range_table_at_useful_mass_one()
    {
        var settings = InterstellarScanSettings.From(null, Mass(1));

        Assert.Equal(400_000, InterstellarScanMath.ComputeBeamRange(settings, 360));
        Assert.Equal(692_000, InterstellarScanMath.ComputeBeamRange(settings, 120));
        Assert.Equal(1_128_000, InterstellarScanMath.ComputeBeamRange(settings, 45));
        Assert.Equal(1_956_000, InterstellarScanMath.ComputeBeamRange(settings, 15));
        Assert.Equal(2_400_000, InterstellarScanMath.ComputeBeamRange(settings, 10));
    }

    [Theory]
    [InlineData(1, 400_000, 2_500_000)]
    [InlineData(2, 500_000, 2_750_000)]
    [InlineData(3, 600_000, 3_000_000)]
    [InlineData(4, 700_000, 3_250_000)]
    [InlineData(5, 800_000, 3_500_000)]
    [InlineData(20, 800_000, 4_000_000)]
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

        Assert.Equal(400_000, settings.BaseRange360);
        Assert.Equal(2_500_000, settings.MaxBeamRange);
        Assert.Equal(2, settings.PulseCostMultiplier);
    }
}
