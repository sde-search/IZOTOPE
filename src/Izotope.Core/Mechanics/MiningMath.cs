using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>Чистая целочисленная математика добычи `mining.t1/t2/t3`.</summary>
public static partial class MiningMath
{
    public const int Scale = 1000;
    public const int AccumulatorScale = 1_000_000;

    public static UInt128 TransferAmount(MiningSettings settings, PropertyChannel channel)
    {
        if (channel.CellsMass == UInt128.Zero
            || channel.EfficiencyPermille <= 0
            || settings.RatePerHour <= 0)
            return UInt128.Zero;

        return (UInt128)settings.RatePerHour
            * (UInt128)channel.EfficiencyPermille
            / (UInt128)Scale;
    }

    public static long RatePerHour(MiningSettings settings, PropertyChannel channel)
    {
        var amount = TransferAmount(settings, channel);
        return amount > (UInt128)long.MaxValue ? long.MaxValue : (long)amount;
    }

    public static int PowerSharePermille(
        MiningSettings settings,
        IReadOnlyList<MaterialFill> cells,
        GameProperty activeProperty)
    {
        var total = UInt128.Zero;
        var power = UInt128.Zero;

        foreach (var cell in cells)
        {
            if (cell.Mass == UInt128.Zero)
                continue;
            if (!FeedsProperty(cell.LedgerId, activeProperty))
                continue;

            total = SaturatingAdd(total, cell.Mass);
            if (cell.LedgerId.Value == settings.PowerSubstance)
                power = SaturatingAdd(power, cell.Mass);
        }

        if (total == UInt128.Zero || power == UInt128.Zero)
            return 0;
        if (power >= total)
            return Scale;

        var scaledPower = power;
        var scaledTotal = total;
        while (scaledPower > UInt128.MaxValue / (UInt128)Scale
            && scaledTotal > (UInt128)Scale)
        {
            scaledPower >>= 1;
            scaledTotal >>= 1;
        }

        if (scaledPower > UInt128.MaxValue / (UInt128)Scale)
            return Scale;

        var share = scaledPower * (UInt128)Scale / scaledTotal;
        return share > (UInt128)Scale ? Scale : (int)share;
    }

    public static long StarRadiusDays(MiningSettings settings, int powerSharePermille)
    {
        var share = powerSharePermille < 0 ? 0 : powerSharePermille > Scale ? Scale : powerSharePermille;
        var min = Math.Max(0, settings.MinRadiusDays);
        var max = Math.Max(min, settings.MaxRadiusDays);
        var range = max - min;
        var days = (UInt128)min + (UInt128)range * (UInt128)share / (UInt128)Scale;
        return days > (UInt128)long.MaxValue ? long.MaxValue : (long)days;
    }

    public static long StarRadiusUnits(MiningSettings settings, int powerSharePermille)
    {
        var days = StarRadiusDays(settings, powerSharePermille);
        if (days <= 0 || settings.UnitsPerDay <= 0)
            return 0;

        var units = (UInt128)days * (UInt128)settings.UnitsPerDay;
        var limit = (UInt128)(long.MaxValue / 4);
        return units > limit ? long.MaxValue / 4 : (long)units;
    }

    public static bool IsPlayerShip(string templateName) =>
        string.Equals(templateName, EntityTemplates.PlayerShip, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.Ship, StringComparison.Ordinal);

    public static bool IsStar(string templateName) =>
        string.Equals(templateName, EntityTemplates.Star, StringComparison.Ordinal);

    public static bool IsPlanet(string templateName) =>
        string.Equals(templateName, EntityTemplates.Planet, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.RockyPlanet, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.GasPlanet, StringComparison.Ordinal);

    public static bool TargetKindAllowed(string target, string templateName)
    {
        if (IsPlayerShip(templateName))
            return false;

        return (target ?? "").Trim().ToLowerInvariant() switch
        {
            "star" => IsStar(templateName),
            "planet" => IsPlanet(templateName),
            _ => true,
        };
    }

    public static bool InReach(
        string templateName,
        long shipX,
        long shipY,
        long targetX,
        long targetY,
        long radiusUnits)
    {
        if (!IsStar(templateName))
            return shipX == targetX && shipY == targetY;

        var dx = (Int128)targetX - shipX;
        var dy = (Int128)targetY - shipY;
        var squared = dx * dx + dy * dy;
        var limit = radiusUnits > 0 ? (Int128)radiusUnits : Int128.Zero;
        return squared <= limit * limit;
    }

    public static LedgerId? PickSubstance(
        int tier,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        string pick)
    {
        LedgerId? lowest = null;
        LedgerId? highest = null;
        LedgerId? richest = null;
        var richestAmount = UInt128.Zero;

        foreach (var (ledger, amount) in balances)
        {
            if (amount == UInt128.Zero)
                continue;
            if (!SubstanceLedgers.AllSubstances.Contains(ledger))
                continue;
            if (ledger == SubstanceLedgers.Slag)
                continue;
            if (SubstanceLedgers.GetTier(ledger) != tier)
                continue;

            if (lowest == null || ledger.Value < lowest.Value.Value)
                lowest = ledger;
            if (highest == null || ledger.Value > highest.Value.Value)
                highest = ledger;
            if (richest == null
                || amount > richestAmount
                || (amount == richestAmount && ledger.Value < richest.Value.Value))
            {
                richest = ledger;
                richestAmount = amount;
            }
        }

        return (pick ?? "").Trim() switch
        {
            "highest" => highest,
            "richest" => richest,
            _ => lowest,
        };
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

    private static UInt128 SaturatingAdd(UInt128 left, UInt128 right) =>
        right > UInt128.MaxValue - left ? UInt128.MaxValue : left + right;
}
