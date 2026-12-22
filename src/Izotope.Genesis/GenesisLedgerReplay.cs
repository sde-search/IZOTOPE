using Izotope.Core.Storage;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Genesis;

/// <summary>
/// Решает, можно ли ещё раз провести эмиссию. Счета леджера переживают повторный Genesis.
/// Проверка идёт по всему плану синтеза (все пять стадий), а не только по эмиссии BIG_BANG.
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

    /// <summary>
    /// Ожидаемые дебеты/кредиты по счетам для всех стадий плана:
    /// эмиссия, MINT→FREE_SPACE, FREE_SPACE→VAULT, MINT/FREE_SPACE→тела, FREE_SPACE→ENTROPY_SINK.
    /// </summary>
    public static IReadOnlyDictionary<AccountId, (UInt128 Debit, UInt128 Credit)> ExpectedPostings(
        GenesisSynthesisPlan plan)
    {
        var postings = new Dictionary<AccountId, (UInt128 Debit, UInt128 Credit)>();

        void Add(AccountId debit, AccountId credit, UInt128 amount)
        {
            if (amount == UInt128.Zero)
                return;
            var d = postings.GetValueOrDefault(debit, (Debit: UInt128.Zero, Credit: UInt128.Zero));
            postings[debit] = (d.Debit + amount, d.Credit);
            var c = postings.GetValueOrDefault(credit, (Debit: UInt128.Zero, Credit: UInt128.Zero));
            postings[credit] = (c.Debit, c.Credit + amount);
        }

        foreach (var (sub, amount) in plan.Emission)
        {
            Add(
                AccountId.From(SystemEntityIds.BigBang, sub),
                AccountId.From(SystemEntityIds.FreeSpace, sub),
                amount);
        }

        foreach (var (sub, amount) in plan.MintToFreeSpace)
        {
            Add(
                AccountId.From(SystemEntityIds.SynthesisMint, sub),
                AccountId.From(SystemEntityIds.FreeSpace, sub),
                amount);
        }

        foreach (var (sub, amount) in plan.ToVault)
        {
            Add(
                AccountId.From(SystemEntityIds.FreeSpace, sub),
                AccountId.From(SystemEntityIds.SynthesisVault, sub),
                amount);
        }

        foreach (var (eid, sub, amount) in plan.MintToEntity)
        {
            var source = plan.Emission.ContainsKey(sub)
                ? SystemEntityIds.FreeSpace
                : SystemEntityIds.SynthesisMint;
            Add(
                AccountId.From(source, sub),
                AccountId.From(eid, sub),
                amount);
        }

        foreach (var (sub, amount) in plan.Entropy)
        {
            Add(
                AccountId.From(SystemEntityIds.FreeSpace, sub),
                AccountId.From(SystemEntityIds.EntropySink, sub),
                amount);
        }

        return postings;
    }

    /// <summary>
    /// Сверяет фактические проводки с полным планом: пустой леджер — Allocate,
    /// точно применённый план — Skip, частичное/чужое состояние — Abort.
    /// </summary>
    public static Decision Evaluate(
        IReadOnlyDictionary<AccountId, (UInt128 Debit, UInt128 Credit)> expected,
        IReadOnlyDictionary<AccountId, PostedAmounts> posted)
    {
        if (expected.Count == 0)
            return Decision.Skip;

        var allZero = true;
        var allMatch = true;
        foreach (var (account, want) in expected)
        {
            var actual = posted.GetValueOrDefault(
                account, new PostedAmounts(UInt128.Zero, UInt128.Zero));
            if (actual.DebitsPosted != UInt128.Zero || actual.CreditsPosted != UInt128.Zero)
                allZero = false;
            if (actual.DebitsPosted != want.Debit || actual.CreditsPosted != want.Credit)
                allMatch = false;
        }

        if (allMatch)
            return Decision.Skip;
        if (allZero)
            return Decision.Allocate;
        return Decision.Abort;
    }

    /// <summary>
    /// Проверяет завершённость всего плана до каких-либо записей в леджер.
    /// Возвращает true, если эмиссию и проводки нужно выполнить; false — если план уже применён.
    /// </summary>
    public static async Task<bool> NeedsAllocationAsync(
        GenesisSynthesisPlan plan,
        ILedgerService ledger,
        Action<string>? log = null)
    {
        var expected = ExpectedPostings(plan);
        if (expected.Count == 0)
            return false;

        var lookupIds = expected.Keys.ToList();
        var postedMap = await ledger.GetPostedBatchAsync(lookupIds);
        var decision = Evaluate(expected, postedMap);

        if (decision == Decision.Abort)
        {
            var mismatches = expected
                .Where(pair =>
                {
                    var actual = postedMap.GetValueOrDefault(
                        pair.Key, new PostedAmounts(UInt128.Zero, UInt128.Zero));
                    return actual.DebitsPosted != pair.Value.Debit
                        || actual.CreditsPosted != pair.Value.Credit;
                })
                .Take(3)
                .Select(pair => pair.Key.ToString())
                .ToList();
            throw new InvalidOperationException(
                "Ledger has a partial or foreign genesis: account postings do not match the full plan " +
                $"({string.Join(", ", mismatches)}). " +
                "Reset the ledger data and run Genesis again.");
        }

        if (decision == Decision.Skip)
        {
            log?.Invoke("  Ledger already holds the full genesis plan, transfers skipped.");
            return false;
        }

        return true;
    }
}
