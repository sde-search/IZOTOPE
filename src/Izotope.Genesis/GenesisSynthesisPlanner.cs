using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Genesis;

/// <summary>
/// Обобщённый послойный планировщик: берёт готовые составы тел и сред,
/// вычисляет глубину вещества по рецептам и строит единый план без типов сущностей.
/// </summary>
public static class GenesisSynthesisPlanner
{
    public static GenesisSynthesisPlan Build(
        IReadOnlyList<(EntityId EntityId, IReadOnlyDictionary<LedgerId, UInt128> Composition)> bodies,
        IReadOnlyList<(EntityId EntityId, IReadOnlyDictionary<LedgerId, UInt128> Composition)> environments,
        IReadOnlyDictionary<LedgerId, UInt128>? precursorBudgets = null)
    {
        var depths = ComputeDepths();
        var maxDepth = depths.Values.DefaultIfEmpty(0).Max();

        var entityDemand = new Dictionary<LedgerId, UInt128>();
        var entityShares = new Dictionary<LedgerId, List<(EntityId EntityId, UInt128 Amount)>>();
        foreach (var (eid, composition) in bodies.Concat(environments))
        {
            foreach (var (sub, amount) in composition)
            {
                if (amount == UInt128.Zero)
                    continue;
                entityDemand[sub] = entityDemand.GetValueOrDefault(sub, UInt128.Zero) + amount;
                if (!entityShares.TryGetValue(sub, out var shares))
                {
                    shares = [];
                    entityShares[sub] = shares;
                }

                shares.Add((eid, amount));
            }
        }

        var mintToEntity = new List<(EntityId, LedgerId, UInt128)>();
        var toVault = new Dictionary<LedgerId, UInt128>();
        var mintToFreeSpace = new Dictionary<LedgerId, UInt128>();
        var entropy = new Dictionary<LedgerId, UInt128>();

        for (var depth = maxDepth; depth >= 1; depth--)
        {
            foreach (var sub in SubstanceLedgers.AllSubstances
                         .Where(substance => depths.GetValueOrDefault(substance, 0) == depth)
                         .OrderBy(substance => substance.Value))
            {
                var entityRaw = entityDemand.GetValueOrDefault(sub, UInt128.Zero);
                if (entityRaw > UInt128.Zero)
                {
                    var plan = RecipeRegistry.PlanSynthesis(sub, entityRaw);
                    MergeInto(entropy, plan.PrecursorsToEntropy);
                    AllocateEntities(sub, plan.ProducedAmount, entityShares, mintToEntity);
                    RecipeStepMath.ExpandOneStep(sub, plan.ProducedAmount, toVault);
                }

                // toVault на этом шаге уже содержит спрос, пришедший от синтеза более глубоких веществ.
                var inputNeed = toVault.GetValueOrDefault(sub, UInt128.Zero);
                if (inputNeed == UInt128.Zero)
                    continue;

                // Спрос мог прийти не кратно партии рецепта (вложенные рецепты и переопределения).
                // Округляем вверх до точной партии, иначе синтез потеряет остаток.
                var aligned = RecipeStepMath.AlignUp(sub, inputNeed);
                // В сейф идёт ровно спрос: излишек партии остаётся в свободном
                // пространстве, иначе проверка сохранения (vault == mint) врёт.

                mintToFreeSpace[sub] = mintToFreeSpace.GetValueOrDefault(sub, UInt128.Zero) + aligned;
                RecipeStepMath.ExpandOneStep(sub, aligned, toVault);
            }
        }

        var emission = new Dictionary<LedgerId, UInt128>();
        foreach (var sub in SubstanceLedgers.AllSubstances
                     .Where(substance => depths.GetValueOrDefault(substance, 0) == 0)
                     .OrderBy(substance => substance.Value))
        {
            var entityAmount = entityDemand.GetValueOrDefault(sub, UInt128.Zero);
            if (entityAmount > UInt128.Zero)
                AllocateEntities(sub, entityAmount, entityShares, mintToEntity);

            var vaultNeed = toVault.GetValueOrDefault(sub, UInt128.Zero);
            var required = entityAmount + vaultNeed + entropy.GetValueOrDefault(sub, UInt128.Zero);
            var budget = precursorBudgets?.GetValueOrDefault(sub, UInt128.Zero) ?? UInt128.Zero;
            emission[sub] = budget >= required && budget > UInt128.Zero ? budget : required;
        }

        return new GenesisSynthesisPlan
        {
            Emission = emission,
            ToVault = toVault,
            MintToFreeSpace = mintToFreeSpace,
            MintToEntity = mintToEntity,
            Entropy = entropy,
        };
    }

    private static Dictionary<LedgerId, int> ComputeDepths()
    {
        var depths = new Dictionary<LedgerId, int>();
        foreach (var substance in SubstanceLedgers.AllSubstances)
            Depth(substance, depths, new HashSet<uint>());
        return depths;
    }

    private static int Depth(LedgerId substance, Dictionary<LedgerId, int> memo, HashSet<uint> visiting)
    {
        if (memo.TryGetValue(substance, out var known))
            return known;
        if (!visiting.Add(substance.Value))
            return 0;

        var recipe = RecipeRegistry.GetRecipe(substance);
        var depth = 0;
        if (recipe != null)
        {
            var max = 0;
            foreach (var (input, _) in recipe.Inputs)
                max = Math.Max(max, Depth(input, memo, visiting));
            depth = 1 + max;
        }

        visiting.Remove(substance.Value);
        memo[substance] = depth;
        return depth;
    }

    private static void AllocateEntities(
        LedgerId substance,
        UInt128 produced,
        Dictionary<LedgerId, List<(EntityId EntityId, UInt128 Amount)>> shares,
        List<(EntityId, LedgerId, UInt128)> target)
    {
        if (produced == UInt128.Zero || !shares.TryGetValue(substance, out var list) || list.Count == 0)
            return;

        var batch = RecipeRegistry.GetExactBatch(substance).BatchSize;
        if (batch == UInt128.Zero)
            batch = UInt128.One;

        // Сначала каждая сущность получает кратные партии, затем остаток синтеза
        // распределяется по остаткам спроса. Это не обрезает мелкие кратные доли
        // (например, стартовый груз) из-за дробного спроса другой сущности.
        var amounts = new UInt128[list.Count];
        var remainders = new UInt128[list.Count];
        var allocated = UInt128.Zero;
        for (var i = 0; i < list.Count; i++)
        {
            var raw = list[i].Amount;
            var floor = batch == UInt128.One ? raw : raw - raw % batch;
            amounts[i] = floor;
            remainders[i] = raw - floor;
            allocated += floor;
        }

        if (allocated > produced)
        {
            var parts = IntegerShareDistributor.DistributeExactParts(
                produced,
                list.Select(share => share.Amount).ToList());
            for (var i = 0; i < list.Count; i++)
            {
                if (parts[i] > UInt128.Zero)
                    target.Add((list[i].EntityId, substance, parts[i]));
            }

            return;
        }

        var extra = produced - allocated;
        if (extra > UInt128.Zero)
        {
            var order = Enumerable.Range(0, list.Count)
                .OrderByDescending(i => remainders[i])
                .ThenBy(i => i)
                .ToList();
            foreach (var index in order)
            {
                if (extra == UInt128.Zero)
                    break;
                var give = remainders[index] < extra ? remainders[index] : extra;
                if (give == UInt128.Zero)
                    continue;
                amounts[index] += give;
                extra -= give;
            }
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (amounts[i] > UInt128.Zero)
                target.Add((list[i].EntityId, substance, amounts[i]));
        }
    }

    private static void MergeInto(Dictionary<LedgerId, UInt128> target, IReadOnlyDictionary<LedgerId, UInt128> source)
    {
        foreach (var (sub, amount) in source)
        {
            if (amount > UInt128.Zero)
                target[sub] = target.GetValueOrDefault(sub, UInt128.Zero) + amount;
        }
    }
}
