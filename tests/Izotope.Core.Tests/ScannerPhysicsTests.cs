using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class ScannerPhysicsTests
{
    [Fact]
    public void Basic_scanner_has_1_10x_ship_speed_and_base_energy()
    {
        var permille = ScannerPhysics.ComputeSignalSpeedPermille(ScannerSpec.Basic);
        Assert.Equal(1_100L, permille);

        var speed = ScannerPhysics.ComputeSignalSpeed(42, ScannerSpec.Basic);
        Assert.Equal(46L, speed); // 42 * 1100 / 1000 = 46

        var cost = ScannerPhysics.ComputePulseEnergyCost(ScannerSpec.Basic, new UInt128(0, 1_000));
        Assert.Equal(new UInt128(0, 1_000), cost);
    }

    [Fact]
    public void Accelerator_materials_increase_speed_in_hundredths_with_quadratic_energy_cost()
    {
        var mid = ScannerSpec.Basic with { QuantumLensMass = 500_000, SupercondMass = 500_000, XeniumMass = 100_000 };
        var high = mid with { SignalMass = 10_000_000, AnomalyMass = 10_000_000 };

        var pBasic = ScannerPhysics.ComputeSignalSpeedPermille(ScannerSpec.Basic);
        var pMid = ScannerPhysics.ComputeSignalSpeedPermille(mid);
        var pHigh = ScannerPhysics.ComputeSignalSpeedPermille(high);

        Assert.True(pMid > pBasic && pMid < 1_200, "Mid scanner should grow by hundredths over basic");
        Assert.True(pHigh > pMid, "Precursor scanner should be faster than mid");

        var baseCost = new UInt128(0, 10_000);
        var costMid = ScannerPhysics.ComputePulseEnergyCost(mid, baseCost);
        var costHigh = ScannerPhysics.ComputePulseEnergyCost(high, baseCost);
        Assert.True(costMid > baseCost);
        Assert.True(costHigh > costMid * 5, "Energy cost must grow quadratically with speed bonus");
    }

    [Fact]
    public void Narrowing_beam_sector_increases_range_proportionally()
    {
        var r360 = ScannerPhysics.ComputeBeamRange(ScannerSpec.Basic, 360, 10_000);
        var r90 = ScannerPhysics.ComputeBeamRange(ScannerSpec.Basic, 90, 10_000);
        var r30 = ScannerPhysics.ComputeBeamRange(ScannerSpec.Basic, 30, 10_000);
        var r1 = ScannerPhysics.ComputeBeamRange(ScannerSpec.Basic, 1, 10_000);

        Assert.Equal(10_000L, r360);
        Assert.Equal(20_000L, r90); // sqrt(360/90) = 2x
        Assert.True(r30 > 34_000L && r30 < 35_000L); // ~3.46x
        Assert.True(r1 > 180_000L); // ~18.97x
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1UL)]
    [InlineData(33UL)]
    [InlineData(100UL)]
    [InlineData(999_999UL)]
    public void Receive_fuel_overhead_conserves_3_percent_and_entropy_remainder(ulong baseFuel)
    {
        var fuel = new UInt128(0, baseFuel);
        var (extra, remainder) = ScannerPhysics.ComputeReceiveFuelOverhead(fuel);

        Assert.Equal(fuel * 3, extra * 100 + remainder);
        Assert.True(remainder < 100);
    }

    [Fact]
    public void Echo_arrival_turn_accounts_for_return_flight_time()
    {
        // Импульс попал на 10-м ходу на дистанции 100, скорость 46 -> возврат ceil(100/46) = 3 хода -> ход 13
        Assert.Equal(13L, ScannerPhysics.ComputeEchoArrivalTurn(hitTurn: 10, distanceToSender: 100, signalSpeed: 46));
        Assert.Equal(10L, ScannerPhysics.ComputeEchoArrivalTurn(hitTurn: 10, distanceToSender: 0, signalSpeed: 46));
    }

    [Fact]
    public void WaveGeometry_ring_and_sector_including_zero_wraparound()
    {
        // Кольцо (100, 150]
        Assert.False(WaveGeometry.IsInWaveRing(0, 0, 100, 0, 100, 150));
        Assert.True(WaveGeometry.IsInWaveRing(0, 0, 120, 0, 100, 150));
        Assert.True(WaveGeometry.IsInWaveRing(0, 0, 150, 0, 100, 150));
        Assert.False(WaveGeometry.IsInWaveRing(0, 0, 151, 0, 100, 150));

        // Узкий сектор 270..300 (вверх и чуть вправо: dx > 0, dy < 0)
        Assert.True(WaveGeometry.IsInSector(0, 0, 100, -1000, 270, 300));
        Assert.False(WaveGeometry.IsInSector(0, 0, -100, -1000, 270, 300));
        Assert.False(WaveGeometry.IsInSector(0, 0, 1000, 1000, 270, 300));

        // Сектор через 0°: 350..20
        Assert.True(WaveGeometry.IsInSector(0, 0, 1000, 0, 350, 20));
        Assert.True(WaveGeometry.IsInSector(0, 0, 1000, 100, 350, 20));
        Assert.True(WaveGeometry.IsInSector(0, 0, 1000, -100, 350, 20));
        Assert.False(WaveGeometry.IsInSector(0, 0, -1000, 0, 350, 20));

        // Полный круг 0..360
        Assert.True(WaveGeometry.IsInSector(0, 0, -500, -500, 0, 360));
    }

    [Fact]
    public void ApproximateBearingDeg_identifies_cardinal_and_diagonal_directions()
    {
        Assert.Equal(0, WaveGeometry.ApproximateBearingDeg(0, 0, 1000, 0));
        Assert.Equal(90, WaveGeometry.ApproximateBearingDeg(0, 0, 0, 1000));
        Assert.Equal(180, WaveGeometry.ApproximateBearingDeg(0, 0, -1000, 0));
        Assert.Equal(270, WaveGeometry.ApproximateBearingDeg(0, 0, 0, -1000));
        Assert.Equal(45, WaveGeometry.ApproximateBearingDeg(0, 0, 1000, 1000));
    }
}
