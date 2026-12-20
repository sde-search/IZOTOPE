using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class ScannerPowerMathTests
{
    private const long BaseRange = 1_000;
    private const long MaxRange = 36_000;

    [Fact]
    public void Full_circle_at_100_percent_gives_base_range()
    {
        Assert.Equal(1_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 360, 100, MaxRange));
    }

    [Fact]
    public void Narrow_beam_15_deg_at_100_percent_is_24x_of_full_circle()
    {
        var full = ScannerPowerMath.ComputeBeamRange(BaseRange, 360, 100, MaxRange);
        var narrow15 = ScannerPowerMath.ComputeBeamRange(BaseRange, 15, 100, MaxRange);
        Assert.Equal(24_000, narrow15);
        Assert.Equal(full * 24, narrow15);
        Assert.Equal(8_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 45, 100, MaxRange));
        Assert.Equal(3_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 120, 100, MaxRange));
        Assert.Equal(36_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 10, 100, MaxRange));
    }

    [Fact]
    public void Narrow_beam_is_capped_by_max_beam_range()
    {
        // 1° при 100% дал бы 360 000, потолок 36 000.
        Assert.Equal(36_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 1, 100, MaxRange));
        Assert.Equal(36_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 10, 100, MaxRange));
    }

    [Fact]
    public void Scanner_power_percent_scales_range_proportionally()
    {
        var norm360 = ScannerPowerMath.ComputeBeamRange(BaseRange, 360, 100, MaxRange);
        var boost360 = ScannerPowerMath.ComputeBeamRange(BaseRange, 360, 150, MaxRange);
        Assert.Equal(1_500, boost360);
        Assert.Equal(norm360 * 150 / 100, boost360);

        var norm45 = ScannerPowerMath.ComputeBeamRange(BaseRange, 45, 100, MaxRange);
        var boost45 = ScannerPowerMath.ComputeBeamRange(BaseRange, 45, 150, MaxRange);
        Assert.Equal(8_000, norm45);
        Assert.Equal(12_000, boost45);
        Assert.Equal(norm45 * 150 / 100, boost45);
    }

    [Fact]
    public void Zero_power_gives_zero_range_and_invalid_width_is_clamped()
    {
        Assert.Equal(0, ScannerPowerMath.ComputeBeamRange(BaseRange, 360, 0, MaxRange));
        // Ширина вне 1..360 зажимается: 0 -> 1° (потолок 36 000), 999 -> 360° (база 1 000).
        Assert.Equal(36_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 0, 100, MaxRange));
        Assert.Equal(1_000, ScannerPowerMath.ComputeBeamRange(BaseRange, 999, 100, MaxRange));
    }
}
