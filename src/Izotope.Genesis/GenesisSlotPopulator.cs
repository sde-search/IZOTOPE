using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

using Izotope.Core.Storage;

namespace Izotope.Genesis;

/// <summary>
/// Заполняет SlotsJson (дерево чертежей) для всех звёзд, планет и стартовых кораблей
/// строго по фактическим массам из LayeredGenesisPlan (совпадающим с TigerBeetle).
/// </summary>
public static class GenesisSlotPopulator
{
    public static List<WorldEntityRecord> Populate(
        IReadOnlyList<WorldEntityRecord> entities,
        LayeredGenesisPlan plan)
    {
        var massesByEntity = new Dictionary<ulong, Dictionary<LedgerId, UInt128>>(entities.Count);

        foreach (var (eid, sub, amt) in plan.Tier3Recipients)
            AddMass(massesByEntity, eid.Value, sub, amt);

        foreach (var (eid, sub, amt) in plan.Tier2DirectRecipients)
            AddMass(massesByEntity, eid.Value, sub, amt);

        var registry = BlueprintRegistry.Default;
        var empty = new Dictionary<LedgerId, UInt128>();
        var result = new List<WorldEntityRecord>(entities.Count);

        foreach (var entity in entities)
        {
            var actual = massesByEntity.TryGetValue((ulong)entity.Id, out var dict) ? dict : empty;
            var node = CelestialBlueprintFactory.CreateForTemplate(entity.TemplateName, actual);
            if (node == null)
            {
                result.Add(entity);
                continue;
            }

            var validation = BlueprintValidator.Validate(node, registry);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException(
                    $"Invalid blueprint for {entity.TemplateName} #{entity.Id}: {string.Join("; ", validation.Errors)}");
            }

            VerifyExactMassMatch(entity, node, actual);

            result.Add(new WorldEntityRecord
            {
                Id = entity.Id,
                TemplateName = entity.TemplateName,
                DisplayName = entity.DisplayName,
                X = entity.X,
                Y = entity.Y,
                SlotsJson = BlueprintSerializer.Serialize(node),
                ParentEntityId = entity.ParentEntityId,
            });
        }

        return result;
    }

    private static void AddMass(
        Dictionary<ulong, Dictionary<LedgerId, UInt128>> map,
        ulong entityId,
        LedgerId sub,
        UInt128 amount)
    {
        if (amount == UInt128.Zero) return;
        if (!map.TryGetValue(entityId, out var dict))
        {
            dict = new Dictionary<LedgerId, UInt128>();
            map[entityId] = dict;
        }
        dict[sub] = dict.GetValueOrDefault(sub, UInt128.Zero) + amount;
    }

    private static void VerifyExactMassMatch(
        WorldEntityRecord entity,
        SlotNode node,
        IReadOnlyDictionary<LedgerId, UInt128> actual)
    {
        var flattened = BlueprintValidator.FlattenTotalMaterials(node);
        if (flattened.Count != actual.Count)
        {
            throw new InvalidOperationException(
                $"Blueprint substance count mismatch for {entity.TemplateName} #{entity.Id}: " +
                $"blueprint={flattened.Count}, ledger={actual.Count}");
        }

        foreach (var (sub, ledgerMass) in actual)
        {
            if (!flattened.TryGetValue(sub, out var bpMass) || bpMass != ledgerMass)
            {
                throw new InvalidOperationException(
                    $"Blueprint mass mismatch for {entity.TemplateName} #{entity.Id}, ledger {sub.Value}: " +
                    $"blueprint={bpMass}, ledger={ledgerMass}");
            }
        }
    }
}
