using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public class RealtimeRateMathTests
{
    [Fact]
    public void Accumulator_3600_steps_of_one_second_equal_one_hour_step()
    {
        var rates = new UInt128[]
        {
            UInt128.Zero, UInt128.One, new UInt128(0, 7), new UInt128(0, 410),
            new UInt128(0, 123_456_789), UInt128.MaxValue / 3600,
        };
        foreach (var rate in rates)
        {
            var hourly = IntegerRateAccumulator.Advance(rate, 3600, 0);
            var remainder = 0L;
            var whole = UInt128.Zero;
            for (var i = 0; i < 3600; i++)
            {
                var step = IntegerRateAccumulator.Advance(rate, 1, remainder);
                whole += step.WholeDelta;
                remainder = step.NewRemainder;
            }

            Assert.Equal(hourly.WholeDelta, whole);
            Assert.Equal(hourly.NewRemainder, remainder);
        }
    }

    [Fact]
    public void Navigation_dt_3600_times_1s_equals_3600s_step()
    {
        var direct = NavigationMath.CalculateStepWithDt(0, 0, 1000, 500, 42, 3600);
        var x = 0L;
        var y = 0L;
        var rem = 0L;
        var rx = 0L;
        var ry = 0L;
        var arrived = false;
        for (var i = 0; i < 3600 && !arrived; i++)
        {
            var step = NavigationMath.CalculateStepWithDt(x, y, 1000, 500, 42, 1, rem, -1, rx, ry);
            x = step.NewX;
            y = step.NewY;
            rem = step.DistRemainder;
            rx = step.RemainderX;
            ry = step.RemainderY;
            arrived = step.Arrived;
        }

        Assert.Equal(direct.NewX, x);
        Assert.Equal(direct.NewY, y);
        Assert.Equal(direct.Arrived, arrived);
    }

    [Fact]
    public void Heading_dt_3600_times_1s_equals_3600s_step()
    {
        var direct = NavigationMath.CalculateHeadingStepWithDt(0, 0, 37, 42, 7200, 3600);
        var x = 0L;
        var y = 0L;
        var rx = 0L;
        var ry = 0L;
        var remaining = 7200L;
        for (var i = 0; i < 3600; i++)
        {
            var step = NavigationMath.CalculateHeadingStepWithDt(x, y, 37, 42, remaining, 1, rx, ry);
            x = step.NewX;
            y = step.NewY;
            rx = step.RemainderX;
            ry = step.RemainderY;
            remaining = step.RemainingSeconds;
        }

        Assert.Equal(direct.NewX, x);
        Assert.Equal(direct.NewY, y);
        Assert.Equal(direct.RemainderX, rx);
        Assert.Equal(direct.RemainderY, ry);
        Assert.Equal(direct.RemainingSeconds, remaining);
    }

    [Fact]
    public void Fuel_flight_burn_dt_3600_times_1s_equals_hourly_plan()
    {
        var settings = FuelSettings.Default;
        var hourly = FuelMath.ComputeFlightBurn(
            settings, "receive", null, new UInt128(0, 5000), new UInt128(0, 5000), UInt128.Zero);
        var remainder = 0L;
        var whole = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var step = FuelMath.ComputeFlightBurnDt(
                settings, "receive", null, new UInt128(0, 5000), new UInt128(0, 5000),
                UInt128.Zero, 1, remainder);
            whole += step.WholeDelta;
            remainder = step.NewRemainder;
        }

        Assert.Equal(hourly.FuelToBurn, whole);
        Assert.Equal(0L, remainder);
    }

    [Fact]
    public void Fuel_idle_harvest_dt_3600_times_1s_equals_hourly_rate()
    {
        var settings = FuelSettings.Default;
        var distance = new UInt128(0, 400_000_000);
        var hourly = FuelMath.ComputeIdleHarvest(
            settings, UInt128.Zero, new UInt128(0, 1_000_000), "silence", distance);
        var remainder = 0L;
        var whole = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var step = FuelMath.ComputeIdleHarvestDt(
                settings, whole, new UInt128(0, 1_000_000), "silence", distance, 1, remainder);
            whole += step.WholeDelta;
            remainder = step.NewRemainder;
        }

        Assert.Equal(hourly, whole);
    }

    [Fact]
    public void Mining_accumulate_dt_and_craft_dt_equal_hourly_steps()
    {
        var numerator = new UInt128(0, 1_234_567);
        var hourly = MiningMath.AccumulateDt(UInt128.Zero, numerator, 3600);
        var progress = UInt128.Zero;
        var planned = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var step = MiningMath.AccumulateDt(progress, numerator, 1);
            planned += step.Planned;
            progress = step.Progress;
        }

        Assert.Equal(hourly.Planned, planned);
        Assert.Equal(hourly.Progress, progress);

        var craftSettings = new CraftSettings(60, 209, 500, 101, 216, 1);
        var channel = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);
        var hourlyCraft = CraftMath.ProgressStepDt(craftSettings, channel, 0, 3600, 0);
        var craftRem = 0L;
        var craftWhole = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var step = CraftMath.ProgressStepDt(craftSettings, channel, 0, 1, craftRem);
            craftWhole += step.WholeDelta;
            craftRem = step.NewRemainder;
        }

        Assert.Equal(hourlyCraft.WholeDelta, craftWhole);
        Assert.Equal(hourlyCraft.NewRemainder, craftRem);
    }

    [Fact]
    public void Wave_radius_dt_3600_times_1s_equals_hourly_step()
    {
        var direct = WaveGeometry.AdvanceRadius(0, 15000, 46, 3600);
        var radius = 0L;
        var rem = 0L;
        for (var i = 0; i < 3600; i++)
        {
            var step = WaveGeometry.AdvanceRadius(radius, 15000, 46, 1, rem);
            radius = step.NewRadius;
            rem = step.NewRemainder;
        }

        Assert.Equal(direct.NewRadius, radius);
        Assert.Equal(46, radius);
    }
}
