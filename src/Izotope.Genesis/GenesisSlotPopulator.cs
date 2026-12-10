using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

using Izotope.Core.Storage;

namespace Izotope.Genesis;

/// <summary>
/// Заполняет SlotsJson (дерево чертежей) для всех звёзд, планет и стартовых кораблей
/// строго по фактическим массам из GenesisSynthesisPlan (совпадающим с TigerBeetle).
/// </summary>
public static class GenesisSlotPopulator
{
    public static List<WorldEntityRecord> Populate(
        IReadOnlyList<WorldEntityRecord> entities,
        GenesisSynthesisPlan plan,
        LabBlueprintCatalog? labCatalog = null)
    {
        var massesByEntity = new Dictionary<ulong, Dictionary<LedgerId, UInt128>>(entities.Count);

        foreach (var (eid, sub, amt) in plan.MintToEntity)
            AddMass(massesByEntity, eid.Value, sub, amt);

        var registry = BlueprintRegistry.Default;
        var empty = new Dictionary<LedgerId, UInt128>();
        var result = new List<WorldEntityRecord>(entities.Count);

        foreach (var entity in entities)
        {
            var actual = massesByEntity.TryGetValue((ulong)entity.Id, out var dict) ? dict : empty;
            if (entity.BlueprintId == BlueprintRegistry.ShipStarterId)
            {
                var shipNode = StarterShipBlueprintFactory.CreateStarterShip();
                VerifyExactMassMatch(entity, shipNode, actual);
                result.Add(WithSlots(entity, shipNode));
                continue;
            }

            var labEntry = entity.BlueprintId == null ? null : labCatalog?.Find(entity.BlueprintId);
            if (labEntry != null)
            {
                var labNode = BuildLabNode(labEntry, actual);
                VerifyExactMassMatch(entity, labNode, actual);
                result.Add(WithSlots(entity, labNode));
                continue;
            }

            // Старый путь для тел без лабораторного чертежа: только Ярусы 2–3.
            var legacy = actual
                .Where(pair => SubstanceLedgers.GetTier(pair.Key) >= 2)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            var node = CelestialBlueprintFactory.CreateForTemplate(entity.TemplateName, legacy);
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

            VerifyExactMassMatch(entity, node, legacy);
            result.Add(WithSlots(entity, node));
        }

        return result;
    }

    private static SlotNode BuildLabNode(
        LabBlueprintEntry entry,
        IReadOnlyDictionary<LedgerId, UInt128> actual)
    {
        var materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        foreach (var (substance, total) in actual.OrderBy(pair => pair.Key.Value))
        {
            var cells = entry.Graph.Nodes
                .Where(node => node.LedgerId == substance.Value)
                .OrderBy(node => node.Id)
                .ToList();
            if (cells.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Lab blueprint {entry.BlueprintId} has no cell for ledger {substance.Value}.");
            }

            var parts = IntegerShareDistributor.DistributeExactParts(
                total,
                cells.Select(node => node.Mass > UInt128.Zero
                    ? node.Mass
                    : node.RandomMass?.Min ?? UInt128.One).ToList());
            for (var i = 0; i < cells.Count; i++)
            {
                if (parts[i] == UInt128.Zero)
                    continue;
                materials["n" + cells[i].Id] = new MaterialFill(substance, parts[i]);
            }
        }

        return new SlotNode
        {
            BlueprintId = entry.BlueprintId,
            Materials = materials,
        };
    }

    private static WorldEntityRecord WithSlots(WorldEntityRecord entity, SlotNode node) => new()
    {
        Id = entity.Id,
        TemplateName = entity.TemplateName,
        DisplayName = entity.DisplayName,
        X = entity.X,
        Y = entity.Y,
        SlotsJson = BlueprintSerializer.Serialize(node),
        ParentEntityId = entity.ParentEntityId,
        BlueprintId = entity.BlueprintId,
        Properties = entity.Properties,
    };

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
