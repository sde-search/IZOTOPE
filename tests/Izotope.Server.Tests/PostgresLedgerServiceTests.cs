using Izotope.Core.Constants;

namespace Izotope.Server.Tests;

public sealed class PostgresLedgerServiceTests
{
    private static AccountId Acc(EntityId entity, LedgerId ledger) => AccountId.From(entity, ledger);

    private static QuantumMass Q(UInt128 value) => new(value);

    [Fact]
    public async Task Batch_shortage_on_second_transfer_rolls_back_first()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var l1 = new LedgerId(1);
        var a = new EntityId(1001);
        var b = new EntityId(1002);
        var c = new EntityId(1003);

        await ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, l1);
        await ledger.CreateAccountAsync(a, l1);
        await ledger.CreateAccountAsync(b, l1);
        await ledger.CreateAccountAsync(c, l1);

        await ledger.TransferAsync(
            Acc(SystemEntityIds.FreeSpace, l1), Acc(a, l1), Q(100), ledger.NextTransferId());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ledger.TransferBatchLinkedAsync([
                (Acc(a, l1), Acc(b, l1), Q(60), ledger.NextTransferId()),
                (Acc(a, l1), Acc(c, l1), Q(60), ledger.NextTransferId()),
            ], linked: true));

        Assert.Contains("insufficient", ex.Message, StringComparison.OrdinalIgnoreCase);

        var postedA = await ledger.GetPostedAsync(Acc(a, l1));
        var postedB = await ledger.GetPostedAsync(Acc(b, l1));
        var postedC = await ledger.GetPostedAsync(Acc(c, l1));

        Assert.Equal((UInt128)100, postedA.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedA.DebitsPosted);
        Assert.Equal(UInt128.Zero, postedB.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedB.DebitsPosted);
        Assert.Equal(UInt128.Zero, postedC.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedC.DebitsPosted);
        Assert.Equal(1L, await test.CountTransfersAsync());
    }

    [Fact]
    public async Task Repeated_same_transfer_ids_do_not_double_amounts()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var l1 = new LedgerId(1);
        var a = new EntityId(1001);
        var b = new EntityId(1002);

        await ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, l1);
        await ledger.CreateAccountAsync(a, l1);
        await ledger.CreateAccountAsync(b, l1);
        await ledger.TransferAsync(
            Acc(SystemEntityIds.FreeSpace, l1), Acc(a, l1), Q(100), ledger.NextTransferId());

        var transferId = ledger.NextTransferId();
        (AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)[] batch =
            [(Acc(a, l1), Acc(b, l1), Q(30), transferId)];

        await ledger.TransferBatchLinkedAsync(batch, linked: true);
        await ledger.TransferBatchLinkedAsync(batch, linked: true);

        var postedA = await ledger.GetPostedAsync(Acc(a, l1));
        var postedB = await ledger.GetPostedAsync(Acc(b, l1));
        Assert.Equal((UInt128)100, postedA.CreditsPosted);
        Assert.Equal((UInt128)30, postedA.DebitsPosted);
        Assert.Equal((UInt128)30, postedB.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedB.DebitsPosted);
        Assert.Equal(new QuantumMass((UInt128)70), await ledger.GetBalanceAsync(Acc(a, l1)));
        Assert.Equal(2L, await test.CountTransfersAsync());
    }

    [Fact]
    public async Task Mixed_batch_with_partially_existing_ids_fails_and_adds_nothing()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var l1 = new LedgerId(1);
        var a = new EntityId(1001);
        var b = new EntityId(1002);
        var c = new EntityId(1003);

        await ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, l1);
        await ledger.CreateAccountAsync(a, l1);
        await ledger.CreateAccountAsync(b, l1);
        await ledger.CreateAccountAsync(c, l1);
        await ledger.TransferAsync(
            Acc(SystemEntityIds.FreeSpace, l1), Acc(a, l1), Q(100), ledger.NextTransferId());

        var existingId = ledger.NextTransferId();
        var newId = ledger.NextTransferId();
        await ledger.TransferBatchLinkedAsync([
            (Acc(a, l1), Acc(b, l1), Q(10), existingId),
        ], linked: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ledger.TransferBatchLinkedAsync([
                (Acc(a, l1), Acc(b, l1), Q(10), existingId),
                (Acc(a, l1), Acc(c, l1), Q(20), newId),
            ], linked: true));

        Assert.Contains("partially", ex.Message, StringComparison.OrdinalIgnoreCase);

        var postedA = await ledger.GetPostedAsync(Acc(a, l1));
        var postedB = await ledger.GetPostedAsync(Acc(b, l1));
        var postedC = await ledger.GetPostedAsync(Acc(c, l1));

        Assert.Equal((UInt128)100, postedA.CreditsPosted);
        Assert.Equal((UInt128)10, postedA.DebitsPosted);
        Assert.Equal((UInt128)10, postedB.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedC.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedC.DebitsPosted);
        Assert.Equal(2L, await test.CountTransfersAsync());
    }

    [Fact]
    public async Task System_account_may_be_overdrawn_game_account_may_not()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var ledger = test.Ledger;
        var l1 = new LedgerId(1);
        var a = new EntityId(1001);
        var b = new EntityId(1002);

        await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, l1);
        await ledger.CreateAccountAsync(a, l1);
        await ledger.CreateAccountAsync(b, l1);

        await ledger.TransferAsync(
            Acc(SystemEntityIds.BigBang, l1), Acc(a, l1), Q(50), ledger.NextTransferId());

        var postedSystem = await ledger.GetPostedAsync(Acc(SystemEntityIds.BigBang, l1));
        Assert.Equal(UInt128.Zero, postedSystem.CreditsPosted);
        Assert.Equal((UInt128)50, postedSystem.DebitsPosted);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ledger.TransferAsync(
                Acc(a, l1), Acc(b, l1), Q(60), ledger.NextTransferId()));

        var postedA = await ledger.GetPostedAsync(Acc(a, l1));
        var postedB = await ledger.GetPostedAsync(Acc(b, l1));
        Assert.Equal((UInt128)50, postedA.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedA.DebitsPosted);
        Assert.Equal(UInt128.Zero, postedB.CreditsPosted);
        Assert.Equal(UInt128.Zero, postedB.DebitsPosted);
    }
}
