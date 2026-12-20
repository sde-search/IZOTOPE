using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Read-only расчёт статуса добычи: каналы, цель, назначение, причины простоя.</summary>
public sealed class MiningStatusService
{
    private readonly IWorldView _world;
    private readonly GlyphCodec _codec;

    public MiningStatusService(IWorldView world, GlyphCodec codec)
    {
        _world = world;
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
    }

    public async Task<MiningStatusResponse> BuildAsync(
        WorldEntityRecord entity,
        IReadOnlyList<GameProperty> attached,
        CancellationToken ct = default)
    {
        var cells = MechanicContextBuilder.ReadMaterials(entity.SlotsJson);
        var catalog = attached
            .GroupBy(property => property.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var channels = new List<MiningChannelStatus>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in attached)
        {
            if (!TryTierOf(property.Reader, out var tier, out var key))
                continue;
            if (!seen.Add(key))
                continue;

            var settings = MiningSettings.From(
                tier, property.Parameters, Randomizer.Default, (ulong)entity.Id);
            var built = MechanicContextBuilder.Build(
                entity, property, catalog, Randomizer.Default, (ulong)entity.Id);
            var share = MiningMath.PowerSharePermille(settings, cells, property);
            var radiusDays = MiningMath.StarRadiusDays(settings, share);
            var radiusUnits = MiningMath.StarRadiusUnits(settings, share);
            var destination = await MiningDestinationResolver.ResolveAsync(
                _world,
                entity,
                attached,
                cells,
                built.TotalMass,
                Randomizer.Default,
                (ulong)entity.Id,
                ct);
            var state = MiningStateJson.Parse(built.StateJson);
            var resolution = await MiningTargetResolver.ResolveAsync(
                _world, entity, settings, radiusUnits, ct, ignoreRadius: true);

            var covered = built.Channel.CellsMass > UInt128.Zero
                && built.Channel.EfficiencyPermille > 0;
            var reasons = new List<string>();
            if (!state.Enabled)
                reasons.Add("disabled");
            if (!covered)
                reasons.Add("not_covered");
            if (settings.RatePerHour <= 0)
                reasons.Add("zero_rate");

            if (resolution == null)
            {
                reasons.Add("no_target");
            }
            else
            {
                var targetResolution = resolution.Value;
                if (!targetResolution.InRange)
                    reasons.Add("out_of_range");
                else if (targetResolution.DistanceFactorPermille <= 0)
                    reasons.Add("zero_distance_factor");

                if (targetResolution.InRange
                    && targetResolution.DistanceFactorPermille > 0)
                {
                    var targetBalances = await _world.GetBalancesAsync(
                        targetResolution.Target.Id, ct);
                    var picked = MiningMath.PickSubstance(
                        tier, targetBalances, settings.SubstancePick);
                    if (picked == null
                        || targetBalances.GetValueOrDefault(picked.Value) == UInt128.Zero)
                    {
                        reasons.Add("target_no_substance");
                    }
                }
            }

            if (destination.Kind == MiningDestination.NoneKind)
                reasons.Add("no_destination");
            else if (destination.Kind == MiningDestination.OwnCargo
                && destination.Free == UInt128.Zero)
                reasons.Add("cargo_full");

            var factor = resolution?.DistanceFactorPermille ?? 0;
            var nominal = MiningMath.TransferAmount(settings, built.Channel);
            var numerator = MiningMath.EffectiveNumerator(
                settings.RatePerHour, built.Channel.EfficiencyPermille, factor);
            var progress = state.Progress % (UInt128)MiningMath.AccumulatorScale;
            var permille = (int)(progress * (UInt128)1000 / (UInt128)MiningMath.AccumulatorScale);

            channels.Add(new MiningChannelStatus
            {
                Key = key,
                Tier = tier,
                Enabled = state.Enabled,
                Covered = covered,
                EfficiencyPermille = built.Channel.EfficiencyPermille,
                PowerSubstance = settings.PowerSubstance,
                PowerSharePermille = share,
                RadiusDays = radiusDays,
                RadiusUnits = radiusUnits,
                NominalRatePerHour = nominal.ToString(CultureInfo.InvariantCulture),
                EffectiveNumeratorPerHour = numerator.ToString(CultureInfo.InvariantCulture),
                Progress = new MiningProgressStatus
                {
                    Value = progress.ToString(CultureInfo.InvariantCulture),
                    Scale = MiningMath.AccumulatorScale,
                    Permille = permille,
                },
                Target = resolution is { } target
                    ? new MiningTargetStatus
                    {
                        Id = target.Target.Id.ToString(CultureInfo.InvariantCulture),
                        Name = target.Target.DisplayName,
                        DisplayName = target.Target.DisplayName,
                        TemplateName = target.Target.TemplateName,
                        Glyph = _codec.EncodeStable(target.Target.X, target.Target.Y),
                        DistanceUnits = target.DistanceUnits,
                        InRange = target.InRange,
                        DistanceFactorPermille = target.DistanceFactorPermille,
                    }
                    : null,
                Destination = DestinationStatus(destination),
                BlockedReasons = reasons,
            });
        }

        return new MiningStatusResponse
        {
            EntityId = entity.Id.ToString(CultureInfo.InvariantCulture),
            Channels = channels,
        };
    }

    private static MiningDestinationStatus DestinationStatus(MiningDestination destination)
    {
        var ownCargo = destination.Kind == MiningDestination.OwnCargo;
        return new MiningDestinationStatus
        {
            Kind = destination.Kind,
            EntityId = destination.EntityId?.ToString(CultureInfo.InvariantCulture),
            Limited = destination.Limited,
            Capacity = ownCargo ? destination.Capacity.ToString(CultureInfo.InvariantCulture) : null,
            Used = ownCargo ? destination.Used.ToString(CultureInfo.InvariantCulture) : null,
            Free = ownCargo ? destination.Free.ToString(CultureInfo.InvariantCulture) : null,
        };
    }

    private static bool TryTierOf(string? reader, out int tier, out string key)
    {
        var normalized = PropertyRules.NormalizeKey(reader);
        for (var candidate = 1; candidate <= 3; candidate++)
        {
            var candidateKey = MiningSettings.KeyForTier(candidate);
            if (!string.Equals(normalized, candidateKey, StringComparison.Ordinal))
                continue;
            tier = candidate;
            key = candidateKey;
            return true;
        }

        tier = 0;
        key = "";
        return false;
    }
}
