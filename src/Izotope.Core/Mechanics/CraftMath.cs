using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>Чистая целочисленная математика производства `craft.t1/t2/t3`.</summary>
public static class CraftMath
{
    public const int Scale = 1000;

    public static long SpeedSubstanceSharePermille(
        uint speedSubstance,
        IReadOnlyList<MaterialFill> cells,
        GameProperty activeProperty)
    {
        var total = UInt128.Zero;
        var speed = UInt128.Zero;

        foreach (var cell in cells)
        {
            if (cell.Mass == UInt128.Zero)
                continue;
            if (!FeedsProperty(cell.LedgerId, activeProperty))
                continue;

            total = SaturatingAdd(total, cell.Mass);
            if (cell.LedgerId.Value == speedSubstance)
                speed = SaturatingAdd(speed, cell.Mass);
        }

        if (total == UInt128.Zero || speed == UInt128.Zero)
            return 0;
        if (speed >= total)
            return Scale;

        var scaledSpeed = speed;
        var scaledTotal = total;
        while (scaledSpeed > UInt128.MaxValue / (UInt128)Scale
            && scaledTotal > (UInt128)Scale)
        {
            scaledSpeed >>= 1;
            scaledTotal >>= 1;
        }

        if (scaledSpeed > UInt128.MaxValue / (UInt128)Scale)
            return Scale;

        var share = scaledSpeed * (UInt128)Scale / scaledTotal;
        return share > (UInt128)Scale ? Scale : (long)share;
    }

    public static long SpeedFactorPermille(CraftSettings settings, int speedSharePermille)
    {
        var share = speedSharePermille < 0 ? 0 : speedSharePermille > Scale ? Scale : speedSharePermille;
        var coefficient = settings.SpeedCoefficientPermille > 0 ? settings.SpeedCoefficientPermille : 0;
        if (share == 0 || coefficient == 0)
            return Scale;

        var bonus = (UInt128)share * (UInt128)coefficient / (UInt128)Scale;
        var factor = (UInt128)Scale + bonus;
        return factor > (UInt128)long.MaxValue ? long.MaxValue : (long)factor;
    }

    public static UInt128 ProgressStep(
        CraftSettings settings,
        PropertyChannel channel,
        int speedSharePermille)
    {
        if (channel.CellsMass == UInt128.Zero
            || channel.EfficiencyPermille <= 0
            || settings.RatePerHour <= 0)
            return UInt128.Zero;

        var baseStep = (UInt128)settings.RatePerHour
            * (UInt128)channel.EfficiencyPermille
            / (UInt128)Scale;
        if (baseStep == UInt128.Zero)
            return UInt128.Zero;

        var factor = (UInt128)SpeedFactorPermille(settings, speedSharePermille);
        if (factor == (UInt128)Scale)
            return baseStep;
        if (baseStep > UInt128.MaxValue / factor)
            return UInt128.MaxValue;

        return baseStep * factor / (UInt128)Scale;
    }

    public static AccumulatorStep ProgressStepDt(
        CraftSettings settings,
        PropertyChannel channel,
        int speedSharePermille,
        long dtSeconds,
        long progressRemainder) =>
        IntegerRateAccumulator.Advance(
            ProgressStep(settings, channel, speedSharePermille),
            dtSeconds,
            progressRemainder);

    public static long EffectiveRatePerHour(
        CraftSettings settings,
        PropertyChannel channel,
        int speedSharePermille)
    {
        var step = ProgressStep(settings, channel, speedSharePermille);
        return step > (UInt128)long.MaxValue ? long.MaxValue : (long)step;
    }

    public static UInt128 RemainingMass(UInt128 totalMass, UInt128 progress) =>
        totalMass > progress ? totalMass - progress : UInt128.Zero;

    public static long EstimatedTicks(UInt128 remainingMass, UInt128 step)
    {
        if (step == UInt128.Zero || remainingMass == UInt128.Zero)
            return 0;

        var quotient = remainingMass / step;
        var remainder = remainingMass % step;
        var ticks = quotient + (remainder == UInt128.Zero ? UInt128.Zero : UInt128.One);
        return ticks > (UInt128)long.MaxValue ? long.MaxValue : (long)ticks;
    }

    public static bool CanBurnFuel(UInt128 available, long fuelPerHour) =>
        fuelPerHour <= 0 || available >= (UInt128)fuelPerHour;

    public static bool ShouldAccrue(long lastTickTurn, long currentTurn) =>
        lastTickTurn < currentTurn;

    public static IReadOnlyList<BlueprintCellRef> RollCells(
        IReadOnlyList<BlueprintGraphNode> nodes,
        string blueprintId,
        ulong entityId,
        long turn)
    {
        var cells = new List<BlueprintCellRef>();
        foreach (var node in nodes)
        {
            var mass = node.Mass;
            if (mass == UInt128.Zero && node.RandomMass != null)
            {
                var seed = RandomSeed.FromText(blueprintId, entityId, (ulong)turn, (ulong)node.Id);
                mass = Randomizer.Roll(node.RandomMass, seed);
            }

            if (mass == UInt128.Zero)
                continue;

            cells.Add(new BlueprintCellRef(node.Id, new LedgerId(node.LedgerId), mass));
        }

        return cells;
    }

    private static bool FeedsProperty(LedgerId cell, GameProperty activeProperty)
    {
        foreach (var substance in activeProperty.Substances)
        {
            if (SubstanceComposition.PassesThreshold(
                    SubstanceComposition.FeedSharePermille(cell, substance)))
                return true;
        }

        return false;
    }

    public static UInt128 SaturatingAdd(UInt128 a, UInt128 b) =>
        a > UInt128.MaxValue - b ? UInt128.MaxValue : a + b;
}
