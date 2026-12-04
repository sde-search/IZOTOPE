using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.TigerBeetle;

namespace Izotope.Genesis;

/// <summary>
/// Решает, можно ли ещё раз провести эмиссию. Счета TigerBeetle переживают повторный Genesis.
/// </summary>
public static class GenesisLedgerReplay
{
    public enum Decision
    {
        Allocate,
        Skip,
        Abort,
    }

    public static Decision Decide(UInt128 postedDebits, UInt128 budget)
    {
        if (postedDebits == UInt128.Zero)
            return Decision.Allocate;
        if (postedDebits == budget)
            return Decision.Skip;
        return Decision.Abort;
    }

    public static async Task<bool> NeedsAllocationAsync(
        IReadOnlyDictionary<LedgerId, UInt128> expectedEmission,
        TigerBeetleLedgerService ledger)
    {
        var allocate = false;
        var skip = false;

        var sysAccounts = SubstanceLedgers.AllPrecursors
            .Select(p => (SystemEntityIds.BigBang, p, true))
            .ToList();
        await ledger.CreateAccountsBatchAsync(sysAccounts);

        var lookupIds = SubstanceLedgers.AllPrecursors
            .Select(p => AccountId.From(SystemEntityIds.BigBang, p))
            .ToList();
        var postedMap = await ledger.GetPostedBatchAsync(lookupIds);

        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var budget = expectedEmission.GetValueOrDefault(prec, UInt128.Zero);
            if (budget == UInt128.Zero) continue;

            var posted = postedMap.GetValueOrDefault(
                AccountId.From(SystemEntityIds.BigBang, prec),
                new PostedAmounts(UInt128.Zero, UInt128.Zero));
            var decision = Decide(posted.DebitsPosted, budget);

            if (decision == Decision.Abort)
            {
                throw new InvalidOperationException(
                    $"TigerBeetle ledger {prec.Value} has debits {posted.DebitsPosted}, budget is {budget}. " +
                    "The data file already contains a previous genesis. Reset the TigerBeetle volume and run Genesis again.");
            }

            if (decision == Decision.Skip) skip = true;
            else allocate = true;
        }

        if (skip && allocate)
        {
            throw new InvalidOperationException(
                "TigerBeetle has a partial genesis. Reset the TigerBeetle volume and run Genesis again.");
        }

        if (skip)
            Console.WriteLine("  TigerBeetle already holds this budget, transfers skipped.");

        return allocate;
    }
}
