using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;

namespace Izotope.Server.Realtime;

/// <summary>
/// Разбор состава сущности и сериализация снимка для player_discovered_entities.
/// Живёт в Realtime, чтобы Features.Turns и Features.Radar не ссылались друг на друга.
/// </summary>
public static class RadarCompositionSnapshotBuilder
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

    public static string BuildSnapshotJson(WorldEntityRecord record)
    {
        var (totalMass, composition, tiers) = Build(record);
        var snapshot = new RadarDiscoveryCompositionSnapshotDto
        {
            TotalMass = totalMass,
            Tiers = tiers,
            Composition = composition,
        };
        return JsonSerializer.Serialize(snapshot);
    }

    public static RadarDiscoveryCompositionSnapshotDto? ParseSnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonSerializer.Deserialize<RadarDiscoveryCompositionSnapshotDto>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static SlotNode? TryDeserialize(string? slotsJson)
    {
        if (string.IsNullOrWhiteSpace(slotsJson))
            return null;
        try
        {
            return BlueprintSerializer.Deserialize(slotsJson);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
