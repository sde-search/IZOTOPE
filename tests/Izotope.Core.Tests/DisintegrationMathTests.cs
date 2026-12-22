using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class DisintegrationMathTests
{
    [Fact]
    public void Compute_splits_input_and_keeps_sum_equal()
    {
        var (output, loss) = DisintegrationMath.Compute(new UInt128(0, 49990), 800);

        Assert.Equal(new UInt128(0, 39992), output);
        Assert.Equal(new UInt128(0, 9998), loss);
        Assert.Equal(new UInt128(0, 49990), output + loss);

        var tiny = DisintegrationMath.Compute(new UInt128(0, 1), 800);
        Assert.Equal(UInt128.Zero, tiny.OutProtium);
        Assert.Equal(UInt128.One, tiny.Loss);

        var full = DisintegrationMath.Compute(new UInt128(0, 1000), 1000);
        Assert.Equal(new UInt128(0, 1000), full.OutProtium);
        Assert.Equal(UInt128.Zero, full.Loss);
    }

    [Fact]
    public void Compute_clamps_yield_to_one_minimum()
    {
        var (output, loss) = DisintegrationMath.Compute(new UInt128(0, 1000), 0);

        Assert.Equal(UInt128.One, output);
        Assert.Equal(new UInt128(0, 999), loss);
        Assert.Equal(new UInt128(0, 1000), output + loss);
    }

    [Fact]
    public void Effective_rate_uses_useful_mass_with_minimum_one_and_saturates()
    {
        Assert.Equal(0, DisintegrationMath.EffectiveRatePerHour(0, new UInt128(0, 5)));
        Assert.Equal(1200, DisintegrationMath.EffectiveRatePerHour(1200, UInt128.Zero));
        Assert.Equal(1200, DisintegrationMath.EffectiveRatePerHour(1200, UInt128.One));
        Assert.Equal(3600, DisintegrationMath.EffectiveRatePerHour(1200, new UInt128(0, 3)));
        Assert.Equal(long.MaxValue, DisintegrationMath.EffectiveRatePerHour(long.MaxValue, new UInt128(0, 2)));
        Assert.Equal(long.MaxValue, DisintegrationMath.EffectiveRatePerHour(1200, UInt128.MaxValue));
    }

    [Fact]
    public void Remaining_seconds_ceils_and_handles_edges()
    {
        Assert.Equal(UInt128.Zero, DisintegrationMath.RemainingSeconds(UInt128.Zero, new UInt128(0, 1200)));
        Assert.Equal(UInt128.Zero, DisintegrationMath.RemainingSeconds(new UInt128(0, 500), UInt128.Zero));
        Assert.Equal(new UInt128(0, 3600), DisintegrationMath.RemainingSeconds(new UInt128(0, 1200), new UInt128(0, 1200)));
        Assert.Equal(new UInt128(0, 149970), DisintegrationMath.RemainingSeconds(new UInt128(0, 49990), new UInt128(0, 1200)));
        Assert.Equal(new UInt128(0, 3603), DisintegrationMath.RemainingSeconds(new UInt128(0, 1201), new UInt128(0, 1200)));
        Assert.Equal(UInt128.MaxValue, DisintegrationMath.RemainingSeconds(UInt128.MaxValue, UInt128.One));
    }

    [Fact]
    public void Settings_defaults_parse_and_validate()
    {
        var defaults = DisintegrationSettings.From(null);
        Assert.Equal(1200, defaults.RatePerHour);
        Assert.Equal(800, defaults.YieldPermille);
        Assert.Equal(216u, defaults.InputSubstance);
        Assert.Equal(101u, defaults.OutputSubstance);
        Assert.Empty(DisintegrationSettings.Validate(new Dictionary<string, string>()));
        Assert.Equal(4, DisintegrationSettings.Schema.Count);

        var custom = DisintegrationSettings.From(new Dictionary<string, string>
        {
            ["rate"] = "600",
            ["yield_permille"] = "950",
            ["input_substance"] = "215",
            ["output_substance"] = "102",
        });
        Assert.Equal(600, custom.RatePerHour);
        Assert.Equal(950, custom.YieldPermille);
        Assert.Equal(215u, custom.InputSubstance);
        Assert.Equal(102u, custom.OutputSubstance);

        Assert.NotEmpty(DisintegrationSettings.Validate(
            new Dictionary<string, string> { ["rate"] = "-1" }));
        Assert.NotEmpty(DisintegrationSettings.Validate(
            new Dictionary<string, string> { ["yield_permille"] = "0" }));
        Assert.NotEmpty(DisintegrationSettings.Validate(
            new Dictionary<string, string> { ["yield_permille"] = "1001" }));
        Assert.NotEmpty(DisintegrationSettings.Validate(
            new Dictionary<string, string> { ["input_substance"] = "999" }));
        Assert.NotEmpty(DisintegrationSettings.Validate(
            new Dictionary<string, string>
            {
                ["input_substance"] = "101",
                ["output_substance"] = "101",
            }));
    }
}
