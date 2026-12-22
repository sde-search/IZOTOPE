using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class PolarMotionMathTests
{
    [Fact]
    public void Orbit_velocity_is_tangent_and_scaled_in_micro_units_per_second()
    {
        var orbit = new OrbitSpec
        {
            StarId = 1,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };

        // t = 0: планета на +X от звезды, скорость направлена по +Y (касательная).
        var atZero = PolarMotionMath.OrbitVelocity(orbit, 0);
        Assert.InRange(Math.Abs(atZero.VxMicroPerSec), 0, 5);
        // R=100, period=4*3600=14400 c -> v ≈ 0.043633 ед./с = 43633 микро-ед./с.
        Assert.InRange(atZero.VyMicroPerSec, 43600, 43670);

        // Четверть оборота (3600 с): планета на +Y, скорость направлена по -X.
        var atQuarter = PolarMotionMath.OrbitVelocity(orbit, 3600);
        Assert.InRange(atQuarter.VxMicroPerSec, -43670, -43600);
        Assert.InRange(Math.Abs(atQuarter.VyMicroPerSec), 0, 5);

        // Пол-оборота (7200 с): скорость по -Y.
        var atHalf = PolarMotionMath.OrbitVelocity(orbit, 7200);
        Assert.InRange(atHalf.VyMicroPerSec, -43670, -43600);

        Assert.Equal((0L, 0L), PolarMotionMath.OrbitVelocity(null, 3600));
        Assert.Equal((0L, 0L), PolarMotionMath.OrbitVelocity(
            orbit with { Radius = 0 }, 3600));
    }

    [Fact]
    public void Heading_and_vector_velocity_match_speed_per_hour()
    {
        // 3600 ед./ч = 1 ед./с = 1_000_000 микро-ед./с.
        var east = PolarMotionMath.HeadingVelocity(0, 3600);
        Assert.InRange(east.VxMicroPerSec, 999_800, 1_000_000);
        Assert.InRange(Math.Abs(east.VyMicroPerSec), 0, 5);

        var south = PolarMotionMath.HeadingVelocity(90, 3600);
        Assert.InRange(Math.Abs(south.VxMicroPerSec), 0, 5);
        Assert.InRange(south.VyMicroPerSec, 999_800, 1_000_000);

        var negative = PolarMotionMath.HeadingVelocity(180, 3600);
        Assert.InRange(negative.VxMicroPerSec, -1_000_000, -999_800);

        var vector = PolarMotionMath.VectorVelocity(300, 400, 3600);
        Assert.InRange(vector.VxMicroPerSec, 599_900, 600_000);
        Assert.InRange(vector.VyMicroPerSec, 799_900, 800_000);

        Assert.Equal((0L, 0L), PolarMotionMath.HeadingVelocity(45, 0));
        Assert.Equal((0L, 0L), PolarMotionMath.VectorVelocity(0, 0, 3600));
    }

    [Fact]
    public void Relative_rates_have_expected_sign_and_units()
    {
        // Наблюдатель в (0,0), цель в (100,0), цель движется на +Y со скоростью 1 ед./с.
        var (bearingRate, distanceRate) = PolarMotionMath.RelativeRates(
            100, 0, 0, 1_000_000);
        Assert.InRange(bearingRate, 572_900, 573_050); // +0.573 °/с в микро-градусах
        Assert.InRange(Math.Abs(distanceRate), 0, 5);

        // Цель движется к наблюдателю по +X: дистанция уменьшается.
        var approaching = PolarMotionMath.RelativeRates(100, 0, -1_000_000, 0);
        Assert.InRange(approaching.DistanceRateMicroUnitsPerSec, -1_000_000, -999_990);
        Assert.InRange(Math.Abs(approaching.BearingRateMicroDegPerSec), 0, 5);

        // Наблюдатель в (100,0) движется на -X? В запросе задаётся относительная скорость.
        var relative = PolarMotionMath.RelativeRates(100, 0, 1_000_000, 0);
        Assert.InRange(relative.DistanceRateMicroUnitsPerSec, 999_990, 1_000_000);

        Assert.Equal((0L, 0L), PolarMotionMath.RelativeRates(0, 0, 1_000_000, 1_000_000));
    }

    [Fact]
    public void Orbit_velocity_combines_with_relative_rates_for_intercept()
    {
        var orbit = new OrbitSpec
        {
            StarId = 1,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        // Корабль в (-100, 0), звезда в 0, планета в четверти оборота в (0, 100),
        // скорость планеты направлена по -X: расстояние до корабля уменьшается,
        // пеленг растёт.
        var target = PolarMotionMath.OrbitVelocity(orbit, 3600);
        var observer = PolarMotionMath.HeadingVelocity(180, 0);
        var (bearingRate, distanceRate) = PolarMotionMath.RelativeRates(
            0 - (-100), 100 - 0,
            target.VxMicroPerSec - observer.VxMicroPerSec,
            target.VyMicroPerSec - observer.VyMicroPerSec);
        Assert.True(bearingRate > 0, $"bearingRate={bearingRate}");
        Assert.True(distanceRate < 0, $"distanceRate={distanceRate}");
    }
}
