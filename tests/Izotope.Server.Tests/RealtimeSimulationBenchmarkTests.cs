using System.Diagnostics;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Server.Realtime;
using Xunit.Abstractions;

namespace Izotope.Server.Tests;

public class RealtimeSimulationBenchmarkTests
{
    private readonly ITestOutputHelper _output;

    public RealtimeSimulationBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Five_hundred_active_entities_one_tick_benchmark()
    {
        const int count = 500;
        var settings = FuelSettings.Default;
        var craftSettings = new CraftSettings(60, 209, 500, 101, 216, 1);
        var channel = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);
        var grid = new SpatialGrid();
        for (var i = 0; i < count; i++)
            grid.Upsert(i + 1, i * 10, i * 5, "Ship");

        // warmup
        _ = NavigationMath.CalculateStepWithDt(0, 0, 1000, 500, 42, 1);
        _ = FuelMath.ComputeFlightBurnDt(settings, "receive", null, UInt128.Zero, UInt128.Zero, UInt128.Zero, 1, 0);

        var phase100 = Stopwatch.StartNew();
        for (var i = 0; i < count; i++)
        {
            var step = NavigationMath.CalculateStepWithDt(i * 10, i * 5, 100000, 50000, 42, 1);
            _ = step.NewX;
            var burn = FuelMath.ComputeFlightBurnDt(
                settings, "receive", null, new UInt128(0, 5000), new UInt128(0, 5000), UInt128.Zero, 1, 0);
            _ = burn.WholeDelta;
        }

        phase100.Stop();

        var phase200 = Stopwatch.StartNew();
        for (var i = 0; i < count; i++)
        {
            var harvest = FuelMath.ComputeIdleHarvestDt(
                settings, UInt128.Zero, new UInt128(0, 50000), "silence",
                new UInt128(0, 400_000_000), 1, 0);
            _ = harvest.WholeDelta;
        }

        phase200.Stop();

        var phase300 = Stopwatch.StartNew();
        for (var i = 0; i < count; i++)
        {
            var wave = WaveGeometry.AdvanceRadius(i, 50000, 46, 1, 0);
            _ = wave.NewRadius;
            var hits = grid.QueryBox(i * 10 - 100, i * 10 + 100, i * 5 - 100, i * 5 + 100);
            _ = hits.Count;
        }

        phase300.Stop();

        var phase400 = Stopwatch.StartNew();
        for (var i = 0; i < count; i++)
        {
            var mining = MiningMath.AccumulateDt(UInt128.Zero, new UInt128(0, 1_000_000), 1);
            _ = mining.Planned;
            var craft = CraftMath.ProgressStepDt(craftSettings, channel, 0, 1, 0);
            _ = craft.WholeDelta;
        }

        phase400.Stop();
        var total = phase100.Elapsed.TotalMilliseconds
            + phase200.Elapsed.TotalMilliseconds
            + phase300.Elapsed.TotalMilliseconds
            + phase400.Elapsed.TotalMilliseconds;

        _output.WriteLine(
            "500 active entities tick benchmark: phase100={0:F3}ms phase200={1:F3}ms phase300={2:F3}ms phase400={3:F3}ms total={4:F3}ms",
            phase100.Elapsed.TotalMilliseconds,
            phase200.Elapsed.TotalMilliseconds,
            phase300.Elapsed.TotalMilliseconds,
            phase400.Elapsed.TotalMilliseconds,
            total);
        Assert.True(total < 100, $"Expected <100ms, got {total:F3}ms");
    }
}
