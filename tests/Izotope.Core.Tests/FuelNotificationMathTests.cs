using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class FuelNotificationMathTests
{
    [Fact]
    public void Step_is_ten_percent_of_tank_at_least_one()
    {
        Assert.Equal(new UInt128(0, 100), FuelNotificationMath.Step(new UInt128(0, 1000)));
        Assert.Equal(new UInt128(0, 5000), FuelNotificationMath.Step(new UInt128(0, 50_000)));
        Assert.Equal(new UInt128(0, 1), FuelNotificationMath.Step(new UInt128(0, 5)));
        Assert.Equal(new UInt128(0, 1), FuelNotificationMath.Step(UInt128.Zero));
    }

    [Fact]
    public void Consumed_bucket_changes_at_each_10_percent_spent()
    {
        var tank = new UInt128(0, 1000);
        Assert.Equal(new UInt128(0, 10), FuelNotificationMath.ConsumedBucket(new UInt128(0, 1000), tank));
        Assert.Equal(new UInt128(0, 10), FuelNotificationMath.ConsumedBucket(new UInt128(0, 901), tank));
        Assert.Equal(new UInt128(0, 9), FuelNotificationMath.ConsumedBucket(new UInt128(0, 900), tank));
        Assert.Equal(new UInt128(0, 9), FuelNotificationMath.ConsumedBucket(new UInt128(0, 801), tank));
        Assert.Equal(new UInt128(0, 8), FuelNotificationMath.ConsumedBucket(new UInt128(0, 800), tank));
        Assert.Equal(new UInt128(0, 1), FuelNotificationMath.ConsumedBucket(new UInt128(0, 1), tank));
        Assert.Equal(UInt128.Zero, FuelNotificationMath.ConsumedBucket(UInt128.Zero, tank));
    }

    [Fact]
    public void PercentRemaining_is_integer_and_clamped()
    {
        var tank = new UInt128(0, 50_000);
        Assert.Equal(100, FuelNotificationMath.PercentRemaining(new UInt128(0, 50_000), tank));
        Assert.Equal(80, FuelNotificationMath.PercentRemaining(new UInt128(0, 40_000), tank));
        Assert.Equal(49, FuelNotificationMath.PercentRemaining(new UInt128(0, 24_999), tank));
        Assert.Equal(0, FuelNotificationMath.PercentRemaining(new UInt128(0, 10), UInt128.Zero));
        Assert.Equal(100, FuelNotificationMath.PercentRemaining(new UInt128(0, 60_000), tank));
    }
}
