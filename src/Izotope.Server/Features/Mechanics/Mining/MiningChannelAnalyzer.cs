using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Результат разбора канала добычи: покрытие, цель, причины простоя и ставки.</summary>
internal sealed record MiningChannelAnalysis(
    bool Covered,
    int EfficiencyPermille,
    int PowerSharePermille,
    long RadiusDays,
    long RadiusUnits,
    LedgerId? Selected,
    MiningTargetResolution? Target,
    IReadOnlyList<string> Reasons,
    UInt128 Nominal,
    UInt128 EffectiveNumerator);

/// <summary>Чистый разбор канала добычи для статуса (без записи в мир).</summary>
internal static class MiningChannelAnalyzer
{
    public static async Task<MiningChannelAnalysis> AnalyzeAsync(
        IWorldView world,
        WorldEntityRecord entity,
        MiningSettings settings,
        int tier,
        IReadOnlyList<MaterialFill> cells,
        MechanicContext built,
        MiningState state,
        MiningDestination destination,
        CancellationToken ct)
    {
        var activeProperty = built.Properties.FirstOrDefault(property =>
            string.Equals(
                Izotope.Core.Blueprints.PropertyRules.NormalizeKey(property.Reader),
                MiningSettings.KeyForTier(tier),
                StringComparison.Ordinal));
        var share = activeProperty == null
            ? 0
            : MiningMath.PowerSharePermille(settings, cells, activeProperty);
        var radiusDays = MiningMath.StarRadiusDays(settings, share);
        var radiusUnits = MiningMath.StarRadiusUnits(settings, share);

        var covered = built.Channel.CellsMass > UInt128.Zero
            && built.Channel.EfficiencyPermille > 0;
        var reasons = new List<string>();
        if (!state.Enabled)
            reasons.Add("disabled");
        if (!covered)
            reasons.Add("not_covered");
        if (settings.RatePerHour <= 0)
            reasons.Add("zero_rate");

        var selected = MiningSubstances.ResolveSelected(tier, state.SelectedSubstance);
        if (selected == null)
            reasons.Add("no_substance");

        MiningTargetResolution? resolution = null;
        var targetSuitable = false;
        if (selected != null)
        {
            resolution = await MiningTargetResolver.ResolveAsync(
                world, entity, settings, radiusUnits, selected, ct, ignoreRadius: true);
            if (resolution != null)
            {
                targetSuitable = true;
            }
            else
            {
                resolution = await MiningTargetResolver.ResolveAsync(
                    world, entity, settings, radiusUnits, null, ct, ignoreRadius: true);
                if (resolution != null)
                    reasons.Add("target_no_substance");
            }
        }
        else
        {
            resolution = await MiningTargetResolver.ResolveAsync(
                world, entity, settings, radiusUnits, null, ct, ignoreRadius: true);
        }

        if (resolution == null)
        {
            reasons.Add("no_target");
        }
        else if (!resolution.Value.InRange)
        {
            reasons.Add("out_of_range");
        }
        else if (resolution.Value.DistanceFactorPermille <= 0)
        {
            reasons.Add("zero_distance_factor");
        }

        if (destination.Kind == MiningDestination.NoneKind)
            reasons.Add("no_destination");
        else if (destination.Kind == MiningDestination.OwnCargo
            && destination.Free == UInt128.Zero)
            reasons.Add("cargo_full");

        var destinationReady = destination.Kind != MiningDestination.NoneKind
            && !(destination.Kind == MiningDestination.OwnCargo
                && destination.Free == UInt128.Zero);
        var usableTarget = targetSuitable
            && resolution is { } found
            && found.InRange
            && found.DistanceFactorPermille > 0;
        var canRun = state.Enabled
            && covered
            && settings.RatePerHour > 0
            && selected != null
            && usableTarget
            && destinationReady;
        var nominal = MiningMath.TransferAmount(settings, built.Channel);
        var numerator = canRun
            ? MiningMath.EffectiveNumerator(
                settings.RatePerHour,
                built.Channel.EfficiencyPermille,
                resolution!.Value.DistanceFactorPermille)
            : UInt128.Zero;

        return new MiningChannelAnalysis(
            covered,
            built.Channel.EfficiencyPermille,
            share,
            radiusDays,
            radiusUnits,
            selected,
            resolution,
            reasons,
            nominal,
            numerator);
    }
}
