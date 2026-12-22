using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Server.Features.Mechanics.Construction;

namespace Izotope.Server.Tests;

public class RealtimeSimulationConservationTests
{
    [Fact]
    public void Flight_fuel_mining_craft_construction_and_wave_are_equivalent_for_3600x1s_and_1x3600s()
    {
        // 1. Полёт к точке: итоговая позиция и остаток дистанции.
        var x = 0L;
        var y = 0L;
        var xRem = 0L;
        var yRem = 0L;
        var distRem = 0L;
        for (var i = 0; i < 3600; i++)
        {
            var step = NavigationMath.CalculateStepWithDt(x, y, 1000, 500, 42, 1, distRem, -1, xRem, yRem);
            x = step.NewX;
            y = step.NewY;
            xRem = step.RemainderX;
            yRem = step.RemainderY;
            distRem = step.DistRemainder;
        }

        var oneHour = NavigationMath.CalculateStepWithDt(0, 0, 1000, 500, 42, 3600);
        Assert.Equal(oneHour.NewX, x);
        Assert.Equal(oneHour.NewY, y);

        // 2. Топливо: 3600 секунд списывают ровно часовой расход, баланс сохраняется (101 = бак + шлак).
        var settings = FuelSettings.Default;
        var burnHourly = FuelMath.ComputeFlightBurn(
            settings, "receive", null, new UInt128(0, 5000), new UInt128(0, 5000), UInt128.Zero);
        var startFuel = new UInt128(0, 1_000_000);
        var fuel = startFuel;
        var slag = UInt128.Zero;
        var burnRem = 0L;
        for (var i = 0; i < 3600; i++)
        {
            var step = FuelMath.ComputeFlightBurnDt(
                settings, "receive", null, new UInt128(0, 5000), new UInt128(0, 5000),
                UInt128.Zero, 1, burnRem);
            burnRem = step.NewRemainder;
            if (step.WholeDelta > UInt128.Zero)
            {
                fuel -= step.WholeDelta;
                slag += step.WholeDelta;
            }
        }

        Assert.Equal(burnHourly.FuelToBurn, slag);
        Assert.Equal(startFuel, fuel + slag);

        // 3. Добыча: 3600 шагов по 1s == один шаг 3600s; переданное из цели равно полученному в трюм.
        var numerator = MiningMath.EffectiveNumerator(60, 750, 900);
        var target = new UInt128(0, 10_000);
        var cargo = UInt128.Zero;
        var progress = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var (planned, next) = MiningMath.AccumulateDt(progress, numerator, 1);
            progress = next;
            var amount = planned <= target ? planned : target;
            target -= amount;
            cargo += amount;
        }

        var (oneHourPlanned, _) = MiningMath.AccumulateDt(UInt128.Zero, numerator, 3600);
        Assert.Equal(oneHourPlanned, cargo);
        Assert.Equal(new UInt128(0, 10_000), target + cargo);

        // 4. Крафт и стройка: накопленный прогресс за 3600×1s равен 1×3600s.
        var craftSettings = new CraftSettings(60, 209, 500, 101, 216, 1);
        var channel = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);
        var craftRem = 0L;
        var craftTotal = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var step = CraftMath.ProgressStepDt(craftSettings, channel, 0, 1, craftRem);
            craftRem = step.NewRemainder;
            craftTotal += step.WholeDelta;
        }

        var craftHourly = CraftMath.ProgressStepDt(craftSettings, channel, 0, 3600, 0);
        Assert.Equal(craftHourly.WholeDelta, craftTotal);

        var buildRem = 0L;
        var buildTotal = UInt128.Zero;
        for (var i = 0; i < 3600; i++)
        {
            var step = ConstructionMath.ProgressStepDt(100, 1000, 0, 1, buildRem);
            buildRem = step.NewRemainder;
            buildTotal += step.WholeDelta;
        }

        Assert.Equal(ConstructionMath.ProgressStepDt(100, 1000, 0, 3600, 0).WholeDelta, buildTotal);

        // 5. Волна: фронт за 3600×1s равен одному часовому шагу.
        var radius = 0L;
        var waveRem = 0L;
        for (var i = 0; i < 3600; i++)
        {
            var step = WaveGeometry.AdvanceRadius(radius, 50000, 460, 1, waveRem);
            radius = step.NewRadius;
            waveRem = step.NewRemainder;
        }

        var waveHourly = WaveGeometry.AdvanceRadius(0, 50000, 460, 3600);
        Assert.Equal(waveHourly.NewRadius, radius);
        Assert.Equal(460, radius);
    }
}
