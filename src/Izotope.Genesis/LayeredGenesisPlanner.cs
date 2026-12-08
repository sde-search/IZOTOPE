using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;

using Izotope.Core.Storage;

namespace Izotope.Genesis;

/// <summary>
/// Строит точный 4-эпохный план синтеза (Ярус 0 → 1 → 2 → 3) без float/double.
/// Все неделимые остатки направляются в ENTROPY_SINK.
/// </summary>
public static class LayeredGenesisPlanner
{
    public static LayeredGenesisPlan Build(
        GenesisConfig config,
        IReadOnlyList<WorldEntityRecord> entities,
        RegionalCompositionProfile? regionalProfile = null)
    {
        var shipEids = entities
            .Where(e => e.TemplateName == "PlayerShip")
            .Select(e => new EntityId((ulong)e.Id))
            .ToList();

        var tier3Buckets = new Dictionary<LedgerId, List<(EntityId EntityId, UInt128 Amount)>>();
        var tier2ShipBuckets = new Dictionary<LedgerId, List<(EntityId EntityId, UInt128 Amount)>>();
        var precursorEntropy = new Dictionary<LedgerId, UInt128>();

        // 1. Раскладка масс тел по шаблонам (или по 3-слойной региональной химии)
        foreach (var entity in entities)
        {
            var mass = config.GetEntityMass(entity.TemplateName);
            if (mass == UInt128.Zero) continue;

            IReadOnlyList<(LedgerId Substance, ulong Weight)> shares;
            if (regionalProfile != null)
                shares = regionalProfile.GetComposition(entity.TemplateName, entity.X, entity.Y);
            else if (!EntityCompositions.ByTemplate.TryGetValue(entity.TemplateName, out shares!))
                continue;

            if (shares.Count == 0) continue;

            var eid = new EntityId((ulong)entity.Id);
            var (parts, remainder) = IntegerShareDistributor.Distribute(mass, shares);

            foreach (var (sub, amt) in parts)
            {
                if (amt == UInt128.Zero) continue;
                if (SubstanceLedgers.GetTier(sub) == 3)
                    AddBucket(tier3Buckets, sub, eid, amt);
                else
                    AddBucket(tier2ShipBuckets, sub, eid, amt);
            }

            if (remainder > UInt128.Zero)
                AddRemainderToEntropy(precursorEntropy, shares[0].Substance, remainder);
        }

        // 2. Среды Яруса 3 (315..322)
        foreach (var (_, envEid, sub) in EntityCompositions.Environments)
        {
            var mass = config.GetEnvironmentMass(sub);
            if (mass > UInt128.Zero)
                AddBucket(tier3Buckets, sub, envEid, mass);
        }

        // 3. Эпоха 4 (Ярус 3): выравниваем к точному BatchSize и разворачиваем на шаг вниз в Ярус 2
        var tier3Recipients = new List<(EntityId, LedgerId, UInt128)>();
        var tier2ToVault = new Dictionary<LedgerId, UInt128>();

        foreach (var c3 in SubstanceLedgers.Tier3)
        {
            if (!tier3Buckets.TryGetValue(c3, out var list) || list.Count == 0) continue;

            UInt128 want3 = UInt128.Zero;
            foreach (var (_, amt) in list) want3 += amt;

            var plan3 = RecipeRegistry.PlanSynthesis(c3, want3);
            TrimRecipients(list, plan3.RemainderAmount);
            MergeInto(precursorEntropy, plan3.PrecursorsToEntropy);

            foreach (var (eid, amt) in list)
            {
                if (amt > UInt128.Zero)
                    tier3Recipients.Add((eid, c3, amt));
            }

            ExpandOneStep(c3, plan3.ProducedAmount, tier2ToVault);
        }

        // 4. Эпоха 3 (Ярус 2, без Slag): материалы для Яруса 3 + изделия кораблей
        var tier2MintToFreeSpace = new Dictionary<LedgerId, UInt128>();
        var tier2DirectRecipients = new List<(EntityId, LedgerId, UInt128)>();
        var tier1ToVault = new Dictionary<LedgerId, UInt128>();

        foreach (var c2 in SubstanceLedgers.Tier2)
        {
            if (c2 == SubstanceLedgers.Slag) continue;

            var forTier3 = tier2ToVault.GetValueOrDefault(c2, UInt128.Zero);
            UInt128 shipTotalProduced = UInt128.Zero;
            if (tier2ShipBuckets.TryGetValue(c2, out var shipList) && shipList.Count > 0)
            {
                UInt128 shipRaw = UInt128.Zero;
                foreach (var (_, amt) in shipList) shipRaw += amt;
                var shipPlan = RecipeRegistry.PlanSynthesis(c2, shipRaw);
                TrimRecipients(shipList, shipPlan.RemainderAmount);
                MergeInto(precursorEntropy, shipPlan.PrecursorsToEntropy);
                shipTotalProduced = shipPlan.ProducedAmount;
                foreach (var (eid, amt) in shipList)
                    if (amt > UInt128.Zero) tier2DirectRecipients.Add((eid, c2, amt));
            }

            if (forTier3 > UInt128.Zero)
                tier2MintToFreeSpace[c2] = forTier3;

            var totalMint2 = forTier3 + shipTotalProduced;
            ExpandOneStep(c2, totalMint2, tier1ToVault);
        }

        // 5. Эпоха 2 (Ярус 1): соединения для Яруса 2 + стартовый протий каждого корабля
        var tier1MintToFreeSpace = new Dictionary<LedgerId, UInt128>();
        var tier1DirectRecipients = new List<(EntityId, LedgerId, UInt128)>();
        var tier0ToVault = new Dictionary<LedgerId, UInt128>();
        var starterProtium = UInt128.Parse(config.StarterShipProtium);

        foreach (var c1 in SubstanceLedgers.Tier1)
        {
            var forTier2 = tier1ToVault.GetValueOrDefault(c1, UInt128.Zero);
            UInt128 shipTotalProduced = UInt128.Zero;
            if (c1 == SubstanceLedgers.Protium && starterProtium > UInt128.Zero)
            {
                foreach (var shipEid in shipEids)
                {
                    var shipPlan = RecipeRegistry.PlanSynthesis(c1, starterProtium);
                    MergeInto(precursorEntropy, shipPlan.PrecursorsToEntropy);
                    if (shipPlan.ProducedAmount > UInt128.Zero)
                    {
                        tier1DirectRecipients.Add((shipEid, c1, shipPlan.ProducedAmount));
                        shipTotalProduced += shipPlan.ProducedAmount;
                    }
                }
            }

            if (forTier2 > UInt128.Zero)
                tier1MintToFreeSpace[c1] = forTier2;

            var totalMint1 = forTier2 + shipTotalProduced;
            ExpandOneStep(c1, totalMint1, tier0ToVault);
        }

        // 6. Эпоха 1 (Ярус 0): точная эмиссия прекурсоров
        var precursorEmission = new Dictionary<LedgerId, UInt128>();
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var required = tier0ToVault.GetValueOrDefault(prec, UInt128.Zero)
                         + precursorEntropy.GetValueOrDefault(prec, UInt128.Zero);
            var configured = config.GetPrecursorBudget(prec);
            precursorEmission[prec] = configured >= required && configured > UInt128.Zero
                ? configured
                : required;
        }

        return new LayeredGenesisPlan
        {
            PrecursorEmission = precursorEmission,
            Tier0ToVault = tier0ToVault,
            PrecursorEntropy = precursorEntropy,
            Tier1MintToFreeSpace = tier1MintToFreeSpace,
            Tier1ToVault = tier1ToVault,
            Tier1DirectRecipients = tier1DirectRecipients,
            Tier2MintToFreeSpace = tier2MintToFreeSpace,
            Tier2ToVault = tier2ToVault,
            Tier2DirectRecipients = tier2DirectRecipients,
            Tier3Recipients = tier3Recipients,
        };
    }

    private static void ExpandOneStep(LedgerId compound, UInt128 amount, Dictionary<LedgerId, UInt128> target)
    {
        if (amount == UInt128.Zero) return;
        var recipe = RecipeRegistry.GetRecipe(compound)
            ?? throw new InvalidOperationException($"Missing recipe for compound {compound.Value}");
        if (amount % recipe.OutputAmount != UInt128.Zero)
            throw new InvalidOperationException(
                $"Compound {compound.Value} amount {amount} is not divisible by recipe output {recipe.OutputAmount}");

        var batches = amount / recipe.OutputAmount;
        foreach (var (sub, perUnit) in recipe.Inputs)
            target[sub] = target.GetValueOrDefault(sub, UInt128.Zero) + batches * perUnit;
    }

    private static void AddRemainderToEntropy(Dictionary<LedgerId, UInt128> entropy, LedgerId substance, UInt128 remainder)
    {
        var (_, perBatch) = RecipeRegistry.GetExactBatch(substance);
        var shares = perBatch.OrderBy(kv => kv.Key.Value).Select(kv => (kv.Key, kv.Value)).ToList();
        var dist = IntegerShareDistributor.DistributeExact(remainder, shares);
        MergeInto(entropy, dist);
    }

    private static void MergeInto(Dictionary<LedgerId, UInt128> target, IReadOnlyDictionary<LedgerId, UInt128> source)
    {
        foreach (var (k, v) in source)
        {
            if (v > UInt128.Zero)
                target[k] = target.GetValueOrDefault(k, UInt128.Zero) + v;
        }
    }

    private static void AddBucket(
        Dictionary<LedgerId, List<(EntityId, UInt128)>> buckets, LedgerId sub, EntityId eid, UInt128 amt)
    {
        if (!buckets.TryGetValue(sub, out var list))
        {
            list = [];
            buckets[sub] = list;
        }
        list.Add((eid, amt));
    }

    private static void TrimRecipients(List<(EntityId EntityId, UInt128 Amount)> recipients, UInt128 remainder)
    {
        var left = remainder;
        for (var i = recipients.Count - 1; i >= 0 && left > UInt128.Zero; i--)
        {
            var (eid, amt) = recipients[i];
            if (amt >= left)
            {
                recipients[i] = (eid, amt - left);
                left = UInt128.Zero;
            }
            else
            {
                recipients[i] = (eid, UInt128.Zero);
                left -= amt;
            }
        }
    }
}
