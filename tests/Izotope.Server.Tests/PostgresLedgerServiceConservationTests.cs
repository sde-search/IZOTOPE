using Izotope.Core.Constants;

namespace Izotope.Server.Tests;

public sealed class PostgresLedgerServiceConservationTests
{
    private static AccountId Acc(EntityId entity, LedgerId ledger) => AccountId.From(entity, ledger);

    private static QuantumMass Q(UInt128 value) => new(value);

    [Fact]
    public async Task After_series_of_transfers_debits_equal_credits_per_ledger()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var l1 = new LedgerId(1);
        var l101 = new LedgerId(101);
        var a = new EntityId(1001);
        var b = new EntityId(1002);
        var c = new EntityId(1003);
        var d = new EntityId(1004);

        await ledger.CreateAccountsBatchAsync([
            (SystemEntityIds.FreeSpace, l1, true),
            (SystemEntityIds.SynthesisMint, l101, true),
            (a, l1, false),
            (b, l1, false),
            (c, l1, false),
            (a, l101, false),
            (d, l101, false),
        ]);

        await ledger.TransferAsync(
            Acc(SystemEntityIds.FreeSpace, l1), Acc(a, l1), Q(1000), ledger.NextTransferId());
        await ledger.TransferAsync(
            Acc(SystemEntityIds.SynthesisMint, l101), Acc(a, l101), Q(500), ledger.NextTransferId());

        await ledger.TransferBatchLinkedAsync([
            (Acc(a, l1), Acc(b, l1), Q(300), ledger.NextTransferId()),
            (Acc(b, l1), Acc(c, l1), Q(100), ledger.NextTransferId()),
            (Acc(a, l101), Acc(d, l101), Q(200), ledger.NextTransferId()),
            (Acc(b, l1), Acc(c, l1), Q(0), ledger.NextTransferId()),
        ], linked: true);

        var sums = await test.QueryLedgerSumsAsync();
        Assert.Equal(2, sums.Count);
        foreach (var (ledgerId, (debits, credits)) in sums)
        {
            Assert.True(debits > UInt128.Zero, $"ledger {ledgerId} should have debits");
            Assert.Equal(debits, credits);
        }

        Assert.Equal((UInt128)1400, sums[1].Debits);
        Assert.Equal((UInt128)700, sums[101].Debits);
    }

    [Fact]
    public async Task Convert_substance_with_entropy_dust_moves_dust_and_is_idempotent()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var protium = new LedgerId(101);
        var slag = new LedgerId(216);
        var ship = new EntityId(2001);

        await ledger.CreateAccountsBatchAsync([
            (SystemEntityIds.SynthesisMint, protium, true),
            (SystemEntityIds.SynthesisMint, slag, true),
            (ship, protium, false),
        ]);
        await ledger.TransferAsync(
            Acc(SystemEntityIds.SynthesisMint, protium),
            Acc(ship, protium),
            Q(1000),
            ledger.NextTransferId());

        await ledger.ConvertSubstanceAsync(
            ship, protium,
            ship, slag,
            Q(300),
            idempotencyKey: "fuel-burn-1",
            entropyDust: Q(5));

        var shipProtium = await ledger.GetBalanceAsync(Acc(ship, protium));
        var shipSlag = await ledger.GetBalanceAsync(Acc(ship, slag));
        var entropySink = await ledger.GetBalanceAsync(Acc(SystemEntityIds.EntropySink, protium));

        Assert.Equal(new QuantumMass((UInt128)695), shipProtium);
        Assert.Equal(new QuantumMass((UInt128)300), shipSlag);
        Assert.Equal(new QuantumMass((UInt128)5), entropySink);

        var transfersAfterFirst = await test.CountTransfersAsync();
        Assert.Equal(4, transfersAfterFirst);

        await ledger.ConvertSubstanceAsync(
            ship, protium,
            ship, slag,
            Q(300),
            idempotencyKey: "fuel-burn-1",
            entropyDust: Q(5));

        Assert.Equal(transfersAfterFirst, await test.CountTransfersAsync());
        Assert.Equal(new QuantumMass((UInt128)695), await ledger.GetBalanceAsync(Acc(ship, protium)));
        Assert.Equal(new QuantumMass((UInt128)300), await ledger.GetBalanceAsync(Acc(ship, slag)));
        Assert.Equal(new QuantumMass((UInt128)5),
            await ledger.GetBalanceAsync(Acc(SystemEntityIds.EntropySink, protium)));

        var sums = await test.QueryLedgerSumsAsync();
        Assert.Equal((UInt128)1305, sums[101].Debits);
        Assert.Equal((UInt128)1305, sums[101].Credits);
        Assert.Equal((UInt128)300, sums[216].Debits);
        Assert.Equal((UInt128)300, sums[216].Credits);
        foreach (var (ledgerId, (debits, credits)) in sums)
            Assert.Equal(debits, credits);
    }

    [Fact]
    public async Task System_account_overdrawn_balance_is_zero_but_posted_returns_raw_numbers()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var l1 = new LedgerId(1);
        var a = new EntityId(1001);

        await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, l1);
        await ledger.CreateAccountAsync(a, l1);

        await ledger.TransferAsync(
            Acc(SystemEntityIds.BigBang, l1), Acc(a, l1), Q(75), ledger.NextTransferId());

        var systemAccount = Acc(SystemEntityIds.BigBang, l1);
        var posted = await ledger.GetPostedAsync(systemAccount);
        Assert.Equal(UInt128.Zero, posted.CreditsPosted);
        Assert.Equal((UInt128)75, posted.DebitsPosted);
        Assert.False(posted.NonNegative);

        var balance = await ledger.GetBalanceAsync(systemAccount);
        Assert.Equal(QuantumMass.Zero, balance);

        var balances = await ledger.GetBalancesAsync([systemAccount, Acc(a, l1)]);
        Assert.Equal(QuantumMass.Zero, balances[systemAccount]);
        Assert.Equal(new QuantumMass((UInt128)75), balances[Acc(a, l1)]);
    }
}
