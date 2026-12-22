using Izotope.Core.Simulation;
using Izotope.Server.Realtime;

namespace Izotope.Server.Tests;

public class RealtimeSpatialAntennaTests
{
    [Fact]
    public void SpatialGrid_upserts_moves_queries_and_removes_entities()
    {
        var grid = new SpatialGrid(cellSize: 100);
        grid.Upsert(1, 10, 10, "Star");
        grid.Upsert(2, 150, 150, "Planet");
        grid.Upsert(3, -250, -250, "Ship");

        Assert.Equal(3, grid.Count);
        var first = grid.QueryBox(0, 20, 0, 20);
        var one = Assert.Single(first);
        Assert.Equal(1, one.Id);
        Assert.Equal("Star", one.TemplateName);

        grid.Upsert(1, 155, 155, "Star");
        Assert.Empty(grid.QueryBox(0, 20, 0, 20));
        Assert.Contains(grid.QueryBox(150, 160, 150, 160), item => item.Id == 1);
        Assert.Contains(grid.QueryBox(150, 160, 150, 160), item => item.Id == 2);

        grid.Remove(1);
        Assert.Equal(2, grid.Count);
        Assert.DoesNotContain(grid.QueryBox(150, 160, 150, 160), item => item.Id == 1);
    }

    [Fact]
    public void Wave_radius_moves_by_dt_and_each_second_stays_fractional()
    {
        var oneSecond = WaveGeometry.AdvanceRadius(0, 15000, 3600, 1);
        Assert.Equal(1, oneSecond.NewRadius);
        Assert.Equal(0, oneSecond.NewRemainder);

        var small = WaveGeometry.AdvanceRadius(0, 15000, 46, 1);
        Assert.Equal(0, small.NewRadius);
        Assert.Equal(46, small.NewRemainder);

        var direct = WaveGeometry.AdvanceRadius(0, 15000, 46, 3600);
        Assert.Equal(46, direct.NewRadius);
        Assert.Equal(0, direct.NewRemainder);
    }

    [Fact]
    public void Antenna_online_supports_utc_and_legacy_turn_fallback()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        Assert.False(AntennaTiming.IsOnline(0, now.AddSeconds(30), 100, now));
        Assert.True(AntennaTiming.IsOnline(0, now.AddSeconds(30), 100, now.AddSeconds(30)));
        Assert.False(AntennaTiming.IsOnline(100, null, 99, now));
        Assert.True(AntennaTiming.IsOnline(100, null, 100, now));
    }

    [Fact]
    public void Antenna_next_offline_uses_seconds_in_realtime_mode()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var realtime = new SimulationOptions
        {
            SimulationMode = "realtime",
            AntennaSwitchSeconds = 30,
        };
        Assert.Equal(now.AddSeconds(30), AntennaTiming.NextOfflineUtc(realtime, now));

        var hourly = new SimulationOptions { SimulationMode = "hourly" };
        Assert.Null(AntennaTiming.NextOfflineUtc(hourly, now));
    }
}
