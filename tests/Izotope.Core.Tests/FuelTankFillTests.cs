using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class FuelTankFillTests
{
    [Fact]
    public void Missing_state_matches_old_ship_fuel_reserve()
    {
        var fill = FuelTankFill.Resolve(null, 51500, 50000);
        Assert.Equal(new UInt128(0, 50000), fill);
        Assert.Equal(new UInt128(0, 1500), FuelTankFill.CargoProtium(51500, fill));
    }

    [Fact]
    public void Explicit_fill_leaves_rest_in_cargo()
    {
        var json = """{"fuel.tank":{"fill":"10"}}""";
        var fill = FuelTankFill.Resolve(json, 51500, 50000);
        Assert.Equal(new UInt128(0, 10), fill);
        Assert.Equal(new UInt128(0, 51490), FuelTankFill.CargoProtium(51500, fill));
    }

    [Fact]
    public void Fill_cannot_exceed_free_or_capacity()
    {
        var json = """{"fuel.tank":{"fill":"999999"}}""";
        Assert.Equal(new UInt128(0, 100), FuelTankFill.Resolve(json, 100, 50000));
        Assert.Equal(new UInt128(0, 50), FuelTankFill.Resolve(json, 5000, 50));
    }

    [Fact]
    public void Balance_splits_into_installed_fill_and_cargo()
    {
        var installed = new UInt128(0, 1000);
        var balance = new UInt128(0, 6000);
        var free = CargoLedger.Free(balance, installed);
        var json = """{"fuel.tank":{"fill":"2000"}}""";
        var fill = FuelTankFill.Resolve(json, free, 4000);
        var cargo = FuelTankFill.CargoProtium(free, fill);
        Assert.Equal(balance, installed + fill + cargo);
    }

    [Fact]
    public void Round_trip_json()
    {
        var written = new FuelTankFill(12345).ToJson();
        var wrapped = "{\"fuel.tank\":" + written + "}";
        Assert.True(FuelTankFill.TryRead(wrapped, out var fill));
        Assert.Equal(new UInt128(0, 12345), fill);
    }
}
