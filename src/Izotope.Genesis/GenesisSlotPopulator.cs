using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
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
        LabBlueprintCatalog? labCatalog = null,
        IReadOnlyDictionary<LedgerId, UInt128>? playerCargo = null,
        ulong worldSeed = 0)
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
            // Свободный стартовый груз лежит на счетах корабля, но не в ячейках чертежа.
            var slotsActual = SlotsComposition(entity, actual, playerCargo);
            if (entity.BlueprintId == BlueprintRegistry.ShipStarterId)
            {
                var shipNode = StarterShipBlueprintFactory.CreateStarterShip();
                VerifyExactMassMatch(entity, shipNode, slotsActual);
                result.Add(WithSlots(entity, shipNode));
                continue;
            }

            var labEntry = entity.BlueprintId == null ? null : labCatalog?.Find(entity.BlueprintId);
            if (labEntry != null)
            {
                var labNode = BuildLabNode(
                    labEntry, slotsActual, (ulong)entity.Id, worldSeed, entity.BlueprintId ?? "");
                VerifyExactMassMatch(entity, labNode, slotsActual);
                result.Add(WithSlots(entity, labNode));
                continue;
            }

            // Старый путь для тел без лабораторного чертежа: только Ярусы 2–3.
            var legacy = slotsActual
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

    /// <summary>Вычитает свободный груз управляемых кораблей; остальное раскладывается по ячейкам.</summary>
    private static IReadOnlyDictionary<LedgerId, UInt128> SlotsComposition(
        WorldEntityRecord entity,
        IReadOnlyDictionary<LedgerId, UInt128> actual,
        IReadOnlyDictionary<LedgerId, UInt128>? playerCargo)
    {
        if (playerCargo == null || playerCargo.Count == 0 || entity.ControllerPlayerId == null)
            return actual;

        var remaining = actual.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var (ledger, cargo) in playerCargo)
        {
            var have = remaining.GetValueOrDefault(ledger, UInt128.Zero);
            if (have < cargo)
                throw new InvalidOperationException(
                    $"Genesis: у сущности {entity.Id} не хватает {SubstanceNames.GetName(ledger)} для стартового груза.");
            var left = have - cargo;
            if (left == UInt128.Zero)
                remaining.Remove(ledger);
            else
                remaining[ledger] = left;
        }

        return remaining;
    }

    private static SlotNode BuildLabNode(
        LabBlueprintEntry entry,
        IReadOnlyDictionary<LedgerId, UInt128> actual,
        ulong entityId,
        ulong worldSeed,
        string blueprintId)
    {
        var cells = entry.Graph.Nodes
            .Select(node => new BlueprintCellRef(
                node.Id,
                new LedgerId(LabBlueprintCatalog.ResolveLedgerId(
                    node, worldSeed, entityId, blueprintId)),
                node.Mass > UInt128.Zero ? node.Mass : node.RandomMass?.Min ?? UInt128.One))
            .ToList();
        return EntityCellPlacement.Place(entry.BlueprintId, cells, actual);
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
        State = entity.State,
        ControllerPlayerId = entity.ControllerPlayerId,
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
