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

    public static async Task<bool> NeedsAllocationAsync(GenesisConfig config, TigerBeetleLedgerService ledger)
    {
        var allocate = false;
        var skip = false;
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var budget = config.GetPrecursorBudget(prec);
            if (budget == UInt128.Zero) continue;

            await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, prec);
            var posted = await ledger.GetPostedAsync(AccountId.From(SystemEntityIds.BigBang, prec));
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
