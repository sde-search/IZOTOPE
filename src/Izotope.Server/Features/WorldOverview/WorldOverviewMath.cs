using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Чистые агрегаты обзора: реальные вещества из слотов и суммы масс по шаблону.
/// </summary>
public static class WorldOverviewMath
{
    public static IReadOnlyList<SubstanceLocationDto> SubstanceLocations(
        IEnumerable<WorldEntityRecord> entities,
        Func<long, long, string> encodeGlyph,
        int limit = 300)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(encodeGlyph);
        var result = new List<SubstanceLocationDto>(Math.Min(limit, 64));
        foreach (var entity in entities)
        {
            if (result.Count >= limit)
                break;

            var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
            if (node == null)
                continue;

            var flat = BlueprintValidator.FlattenTotalMaterials(node);
            foreach (var (sub, mass) in flat.OrderBy(pair => pair.Key.Value))
            {
                if (result.Count >= limit)
                    break;
                result.Add(new SubstanceLocationDto
                {
                    EntityName = entity.DisplayName,
                    Glyph = encodeGlyph(entity.X, entity.Y),
                    SubstanceName = SubstanceNames.GetName(sub),
                    Amount = new QuantumMass(mass),
                    BlueprintId = entity.BlueprintId,
                });
            }
        }

        return result;
    }

    public static WorldEntityRecord? PlayerShip(
        IEnumerable<WorldEntityRecord> entities,
        Izotope.Infrastructure.Postgres.PlayerRecord? player) =>
        player == null ? null : entities.FirstOrDefault(entity => entity.Id == player.ShipEntityId);

    public static IReadOnlyList<AccountAllocationDto> AllocatedByTemplate(
        IEnumerable<WorldEntityRecord> entities)
    {
        var masses = new Dictionary<string, UInt128>(StringComparer.Ordinal);
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            counts[entity.TemplateName] = counts.GetValueOrDefault(entity.TemplateName) + 1;
            var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
            if (node == null)
                continue;

            var flat = BlueprintValidator.FlattenTotalMaterials(node);
            UInt128 total = UInt128.Zero;
            foreach (var mass in flat.Values)
                total += mass;
            masses[entity.TemplateName] = masses.GetValueOrDefault(entity.TemplateName, UInt128.Zero) + total;
        }

        return counts
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new AccountAllocationDto
            {
                TemplateName = pair.Key,
                EntityCount = pair.Value,
                AllocatedMass = new QuantumMass(masses.GetValueOrDefault(pair.Key, UInt128.Zero)),
            })
            .ToList();
    }
}
