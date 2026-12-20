using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Radar;

/// <summary>Разбор состава сущности для карточки открытой цели (без БД и без сырых координат).</summary>
internal static class RadarContactCompositionMath
{
    public static (string TotalMass, IReadOnlyList<RadarContactSubstanceDto> Composition, IReadOnlyList<int> Tiers)
        Build(WorldEntityRecord record)
    {
        var node = TryDeserialize(record.SlotsJson);
        if (node == null)
            return ("0", [], []);

        var totals = BlueprintValidator.FlattenTotalMaterials(node);
        if (totals.Count == 0)
            return ("0", [], []);

        var total = UInt128.Zero;
        foreach (var mass in totals.Values)
            total += mass;

        var composition = new List<RadarContactSubstanceDto>();
        foreach (var (substance, mass) in totals.OrderBy(pair => pair.Key.Value))
        {
            var share = total == UInt128.Zero
                ? 0
                : (int)UInt128.Min((UInt128)1_000, mass * 1_000 / total);
            composition.Add(new RadarContactSubstanceDto
            {
                SubstanceId = substance.Value.ToString(CultureInfo.InvariantCulture),
                Name = SubstanceNames.GetName(substance),
                Tier = SubstanceNames.TierOf(substance),
                Amount = mass.ToString(CultureInfo.InvariantCulture),
                SharePermille = share,
            });
        }

        var tiers = composition
            .Select(line => line.Tier)
            .Where(tier => tier >= 0)
            .Distinct()
            .OrderBy(tier => tier)
            .ToList();
        return (total.ToString(CultureInfo.InvariantCulture), composition, tiers);
    }

    private static SlotNode? TryDeserialize(string? slotsJson)
    {
        if (string.IsNullOrWhiteSpace(slotsJson))
            return null;
        try
        {
            return BlueprintSerializer.Deserialize(slotsJson);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
