using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class PointCourseMathTests
{
    [Theory]
    [InlineData(0, 100, 100L, 0L)]
    [InlineData(90_000, 100, 0L, 100L)]
    [InlineData(180_000, 100, -100L, 0L)]
    [InlineData(270_000, 100, 0L, -100L)]
    public void Cardinal_bearings_give_exact_integer_offsets(
        int bearingMillideg, long distance, long expectedDx, long expectedDy)
    {
        Assert.True(PointCourseMath.TryOffsetFromPolar(
            bearingMillideg, distance, out var dx, out var dy));
        Assert.Equal(expectedDx, dx);
        Assert.Equal(expectedDy, dy);
    }

    [Fact]
    public void Fractional_millidegrees_use_cordic_rounding()
    {
        Assert.True(PointCourseMath.TryOffsetFromPolar(34_125, 10_000, out var dx, out var dy));
        // cos(34.125°)≈0.82794, sin≈0.56082 — точность CORDIC выше миллиградуса.
        Assert.InRange(dx, 8_250, 8_310);
        Assert.InRange(dy, 5_580, 5_640);
        Assert.True(PointCourseMath.TryOffsetFromPolar(359_999, 1000, out var nearDx, out var nearDy));
        Assert.InRange(nearDx, 999, 1000);
        Assert.InRange(nearDy, -1, 1);
    }

    [Theory]
    [InlineData(-1, 100)]
    [InlineData(360_000, 100)]
    [InlineData(0, 0)]
    [InlineData(0, -1)]
    [InlineData(0, PointCourseMath.MaxPointCourseDistance + 1)]
    public void Rejects_out_of_range_bearing_or_distance(int bearingMillideg, long distance)
    {
        Assert.False(PointCourseMath.TryOffsetFromPolar(bearingMillideg, distance, out var dx, out var dy));
        Assert.Equal(0, dx);
        Assert.Equal(0, dy);
    }

    [Fact]
    public void Max_distance_is_accepted_and_coords_add_checks_long_overflow()
    {
        Assert.True(PointCourseMath.TryOffsetFromPolar(
            0, PointCourseMath.MaxPointCourseDistance, out var dx, out var dy));
        Assert.Equal(PointCourseMath.MaxPointCourseDistance, dx);
        Assert.Equal(0, dy);
        Assert.True(PointCourseMath.TryAddCoords(100, -50, dx, dy, out var tx, out var ty));
        Assert.Equal(10_000_100, tx);
        Assert.Equal(-50, ty);

        Assert.True(PointCourseMath.TryAddCoords(long.MaxValue - 1, 0, 1, 0, out var maxX, out _));
        Assert.Equal(long.MaxValue, maxX);
        Assert.False(PointCourseMath.TryAddCoords(long.MaxValue, 0, 1, 0, out _, out _));
        Assert.False(PointCourseMath.TryAddCoords(0, long.MinValue, 0, -1, out _, out _));
    }
}
