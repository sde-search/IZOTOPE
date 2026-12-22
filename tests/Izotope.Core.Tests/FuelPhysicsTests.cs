using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class FuelPhysicsTests
{
    private sealed class TestModifier(long deltaPermille) : IFuelConsumptionModifier
    {
        public long GetDeltaPermille(string antennaMode) => deltaPermille;
    }

    [Fact]
    public void Flight_burn_silence_gives_24_hours_on_default_tank()
    {
        var plan = FuelPhysics.ComputeFlightBurn("silence");
        Assert.Equal(new UInt128(0, 410), plan.FuelToBurn);
        Assert.Equal(plan.FuelToBurn, plan.SlagProduced);
        Assert.True(plan.FuelToBurn * 24 <= FuelPhysics.DefaultTankCapacity);
    }

    [Fact]
    public void Flight_burn_receive_adds_3_percent_and_preserves_remainder()
    {
        var plan = FuelPhysics.ComputeFlightBurn("receive");
        // 410 * 3 = 1230 -> extra = 12, remainder = 30
        Assert.Equal(new UInt128(0, 422), plan.FuelToBurn);
        Assert.Equal(new UInt128(0, 422), plan.SlagProduced);
        Assert.Equal(new UInt128(0, 30), plan.EntropyRemainder);
    }

    [Fact]
    public void Modifiers_adjust_flight_burn_in_integers()
    {
        var savings = FuelPhysics.ComputeFlightBurn("silence", [new TestModifier(-100)]); // -10%
        Assert.Equal(new UInt128(0, 369), savings.FuelToBurn);

        var heavy = FuelPhysics.ComputeFlightBurn("silence", [new TestModifier(200)]); // +20%
        Assert.Equal(new UInt128(0, 492), heavy.FuelToBurn);
    }

    [Fact]
    public void Idle_harvest_fills_tank_five_times_faster_in_silence_and_slowly_when_active()
    {
        var cap = new UInt128(0, FuelPhysics.DefaultTankCapacity);
        var silent = FuelPhysics.ComputeIdleHarvest(UInt128.Zero, cap, "silence");
        Assert.Equal(new UInt128(0, 4_200), silent);
        Assert.True(silent * 3 >= cap);

        var active = FuelPhysics.ComputeIdleHarvest(UInt128.Zero, cap, "transmit");
        Assert.Equal(new UInt128(0, 500), active);

        // Не переполняет бак
        var nearFull = FuelPhysics.ComputeIdleHarvest(cap - 50, cap, "silence");
        Assert.Equal(new UInt128(0, 50), nearFull);
        Assert.Equal(UInt128.Zero, FuelPhysics.ComputeIdleHarvest(cap, cap, "silence"));
    }

    [Fact]
    public void Only_radar_active_is_duplex_and_disallowed_in_flight()
    {
        Assert.True(FuelPhysics.IsDuplexMode("radar-active"));
        Assert.False(FuelPhysics.IsDuplexMode("silence"));
        Assert.False(FuelPhysics.IsDuplexMode("receive"));
        Assert.False(FuelPhysics.IsDuplexMode("transmit"));
    }
}
