using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class CargoLedgerTests
{
    [Fact]
    public void Free_subtracts_installed_and_never_goes_negative()
    {
        Assert.Equal(new UInt128(0, 51500), CargoLedger.Free(new UInt128(0, 100000), new UInt128(0, 48500)));
        Assert.Equal(UInt128.Zero, CargoLedger.Free(new UInt128(0, 100), new UInt128(0, 200)));
    }

    [Fact]
    public void ShipFuelReserve_is_minimum_of_free_protium_and_tank()
    {
        Assert.Equal(new UInt128(0, 50000), CargoLedger.ShipFuelReserve(new UInt128(0, 51500), new UInt128(0, 50000)));
        Assert.Equal(new UInt128(0, 100), CargoLedger.ShipFuelReserve(new UInt128(0, 100), new UInt128(0, 50000)));
    }

    [Fact]
    public void FreeCargoMass_subtracts_installed_and_protium_reserve()
    {
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = new UInt128(0, 100000),
        };
        var installed = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = new UInt128(0, 48500),
        };

        Assert.Equal(
            new UInt128(0, 1500),
            CargoLedger.FreeCargoMass(balances, installed, new UInt128(0, 50000)));
    }

    [Fact]
    public void FreeCargoMass_saturates_instead_of_overflowing()
    {
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = UInt128.MaxValue,
            [SubstanceLedgers.Aqua] = UInt128.MaxValue,
        };
        var installed = new Dictionary<LedgerId, UInt128>();

        Assert.Equal(UInt128.MaxValue, CargoLedger.FreeCargoMass(balances, installed, UInt128.Zero));
    }

    [Fact]
    public void Fits_compares_incoming_with_free_mass()
    {
        Assert.True(CargoLedger.Fits(new UInt128(0, 100), new UInt128(0, 100)));
        Assert.True(CargoLedger.Fits(new UInt128(0, 100), new UInt128(0, 99)));
        Assert.False(CargoLedger.Fits(new UInt128(0, 100), new UInt128(0, 101)));
    }
}
