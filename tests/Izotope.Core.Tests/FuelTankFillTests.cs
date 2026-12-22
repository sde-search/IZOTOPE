using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class FuelTankFillTests
{
    [Fact]
    public void Missing_state_counts_installed_protium_cell_as_fuel()
    {
        var fill = FuelTankFill.Resolve(null, balanceProtium: 10, installedProtium: 10, tankCapacity: 50000);
        Assert.Equal(new UInt128(0, 10), fill);
        Assert.Equal(UInt128.Zero, FuelTankFill.CargoProtium(10, fill));
    }

    [Fact]
    public void Missing_state_limits_by_balance_and_tank_capacity()
    {
        var fill = FuelTankFill.Resolve(null, 51500, 40650, 50000);
        Assert.Equal(new UInt128(0, 50000), fill);
        Assert.Equal(new UInt128(0, 1500), FuelTankFill.CargoProtium(51500, fill));
    }

    [Fact]
    public void Legacy_state_without_version_adds_installed_cell_once()
    {
        var legacyZero = """{"fuel.tank":{"fill":"0"}}""";
        Assert.Equal(
            new UInt128(0, 40650),
            FuelTankFill.Resolve(legacyZero, balanceProtium: 40750, installedProtium: 40650, tankCapacity: 50000));

        var legacyFree = """{"fuel.tank":{"fill":"100"}}""";
        Assert.Equal(
            new UInt128(0, 40750),
            FuelTankFill.Resolve(legacyFree, 40750, 40650, 50000));
    }

    [Fact]
    public void Version_2_fill_is_authoritative_and_leaves_rest_in_cargo()
    {
        var json = "{\"fuel.tank\":" + new FuelTankFill(10).ToJson() + "}";
        var fill = FuelTankFill.Resolve(json, 51500, 0, 50000);
        Assert.Equal(new UInt128(0, 10), fill);
        Assert.Equal(new UInt128(0, 51490), FuelTankFill.CargoProtium(51500, fill));
    }

    [Fact]
    public void Fill_cannot_exceed_balance_or_capacity()
    {
        var json = "{\"fuel.tank\":" + new FuelTankFill(999999).ToJson() + "}";
        Assert.Equal(new UInt128(0, 100), FuelTankFill.Resolve(json, 100, 0, 50000));
        Assert.Equal(new UInt128(0, 50), FuelTankFill.Resolve(json, 5000, 0, 50));
    }

    [Fact]
    public void Balance_splits_into_fill_and_cargo_including_installed_cell()
    {
        var installed = new UInt128(0, 40650);
        var balance = new UInt128(0, 60000);
        var fill = FuelTankFill.Resolve(null, balance, installed, 50000);
        var cargo = FuelTankFill.CargoProtium(balance, fill);
        Assert.Equal(new UInt128(0, 50000), fill);
        Assert.Equal(new UInt128(0, 10000), cargo);
        Assert.Equal(balance, fill + cargo);
    }

    [Fact]
    public void Free_tank_reserve_is_part_of_fill_above_installed_cell()
    {
        Assert.Equal(new UInt128(0, 9350), FuelTankFill.FreeTankReserve(50000, 40650));
        Assert.Equal(UInt128.Zero, FuelTankFill.FreeTankReserve(10, 40650));
    }

    [Fact]
    public void Empty_installed_cell_puts_full_starting_protium_into_tank()
    {
        var fill = FuelTankFill.Resolve(null, balanceProtium: 50000, installedProtium: 0, tankCapacity: 50000);
        Assert.Equal(new UInt128(0, 50000), fill);
        Assert.Equal(UInt128.Zero, FuelTankFill.CargoProtium(50000, fill));
    }

    [Fact]
    public void Round_trip_json()
    {
        var written = new FuelTankFill(12345).ToJson();
        Assert.Contains("\"v\":\"2\"", written, StringComparison.Ordinal);
        var wrapped = "{\"fuel.tank\":" + written + "}";
        Assert.True(FuelTankFill.TryRead(wrapped, out var fill));
        Assert.Equal(new UInt128(0, 12345), fill);
    }
}
