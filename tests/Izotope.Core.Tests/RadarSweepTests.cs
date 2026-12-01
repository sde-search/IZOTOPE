using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class RadarSweepTests
{
    [Fact]
    public void Hears_inside_radius_and_rejects_diagonal_outside_circle()
    {
        Assert.True(RadarSweep.Hears(0, 0, 3_000, 0, 4_000));
        Assert.True(RadarSweep.Hears(0, 0, 4_000, 0, 4_000));
        Assert.False(RadarSweep.Hears(0, 0, 3_000, 3_000, 4_000));
    }

    [Fact]
    public void Kind_stays_unknown_until_the_same_point()
    {
        Assert.Equal("unknown", RadarSweep.ContactKind(0, 0, 1, 0, "Star"));
        Assert.Equal("RockyPlanet", RadarSweep.ContactKind(5, 5, 5, 5, "RockyPlanet"));
    }
}
