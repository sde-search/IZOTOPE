using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Genesis;

namespace Izotope.Server.Tests;

public sealed class GenesisLedgerReplayTests
{
    private static GenesisSynthesisPlan SamplePlan() => new()
    {
        Emission = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(1)] = 100,
            [new LedgerId(2)] = 50,
        },
        MintToFreeSpace = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = 20,
        },
        ToVault = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(1)] = 30,
        },
        MintToEntity = [(new EntityId(42), new LedgerId(1), 70), (new EntityId(42), SubstanceLedgers.Protium, 20)],
        Entropy = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(2)] = 5,
        },
    };

    [Fact]
    public void Expected_postings_cover_all_five_stages()
    {
        var expected = GenesisLedgerReplay.ExpectedPostings(SamplePlan());

        var bigBang1 = AccountId.From(SystemEntityIds.BigBang, new LedgerId(1));
        Assert.Equal((new UInt128(0, 100), UInt128.Zero), expected[bigBang1]);

        var free1 = AccountId.From(SystemEntityIds.FreeSpace, new LedgerId(1));
        Assert.Equal((new UInt128(0, 30 + 70), new UInt128(0, 100)), expected[free1]);

        var vault1 = AccountId.From(SystemEntityIds.SynthesisVault, new LedgerId(1));
        Assert.Equal((UInt128.Zero, new UInt128(0, 30)), expected[vault1]);

        var entity1 = AccountId.From(new EntityId(42), new LedgerId(1));
        Assert.Equal((UInt128.Zero, new UInt128(0, 70)), expected[entity1]);

        var mint101 = AccountId.From(SystemEntityIds.SynthesisMint, SubstanceLedgers.Protium);
        Assert.Equal((new UInt128(0, 40), UInt128.Zero), expected[mint101]);
        var free101 = AccountId.From(SystemEntityIds.FreeSpace, SubstanceLedgers.Protium);
        Assert.Equal((UInt128.Zero, new UInt128(0, 20)), expected[free101]);
        var entity101 = AccountId.From(new EntityId(42), SubstanceLedgers.Protium);
        Assert.Equal((UInt128.Zero, new UInt128(0, 20)), expected[entity101]);

        var free2 = AccountId.From(SystemEntityIds.FreeSpace, new LedgerId(2));
        Assert.Equal((new UInt128(0, 5), new UInt128(0, 50)), expected[free2]);
        var entropy2 = AccountId.From(SystemEntityIds.EntropySink, new LedgerId(2));
        Assert.Equal((UInt128.Zero, new UInt128(0, 5)), expected[entropy2]);
    }

    [Fact]
    public void Evaluate_distinguishes_empty_complete_and_partial_ledger()
    {
        var expected = GenesisLedgerReplay.ExpectedPostings(SamplePlan());
        var empty = new Dictionary<AccountId, PostedAmounts>();
        Assert.Equal(GenesisLedgerReplay.Decision.Allocate, GenesisLedgerReplay.Evaluate(expected, empty));

        var complete = expected.ToDictionary(
            pair => pair.Key,
            pair => new PostedAmounts(CreditsPosted: pair.Value.Credit, DebitsPosted: pair.Value.Debit));
        Assert.Equal(GenesisLedgerReplay.Decision.Skip, GenesisLedgerReplay.Evaluate(expected, complete));

        var partial = new Dictionary<AccountId, PostedAmounts>
        {
            [AccountId.From(SystemEntityIds.BigBang, new LedgerId(1))] =
                new PostedAmounts(CreditsPosted: UInt128.Zero, DebitsPosted: new UInt128(0, 100)),
        };
        Assert.Equal(GenesisLedgerReplay.Decision.Abort, GenesisLedgerReplay.Evaluate(expected, partial));

        var doubleEmission = new Dictionary<AccountId, PostedAmounts>(complete)
        {
            [AccountId.From(SystemEntityIds.BigBang, new LedgerId(1))] =
                new PostedAmounts(CreditsPosted: UInt128.Zero, DebitsPosted: new UInt128(0, 200)),
        };
        Assert.Equal(GenesisLedgerReplay.Decision.Abort, GenesisLedgerReplay.Evaluate(expected, doubleEmission));
    }

    [Fact]
    public async Task NeedsAllocation_skips_empty_plan_without_ledger_reads()
    {
        var plan = new GenesisSynthesisPlan
        {
            Emission = new Dictionary<LedgerId, UInt128>(),
            MintToFreeSpace = new Dictionary<LedgerId, UInt128>(),
            ToVault = new Dictionary<LedgerId, UInt128>(),
            MintToEntity = [],
            Entropy = new Dictionary<LedgerId, UInt128>(),
        };
        var ledger = new FakeLedger();

        Assert.False(await GenesisLedgerReplay.NeedsAllocationAsync(plan, ledger));
        Assert.Equal(0, ledger.CreateAccountsBatchCalls);
    }

    [Fact]
    public async Task NeedsAllocation_checks_plan_before_creating_accounts()
    {
        var plan = SamplePlan();
        var expected = GenesisLedgerReplay.ExpectedPostings(plan);
        var ledger = new FakeLedger();

        var allocate = await GenesisLedgerReplay.NeedsAllocationAsync(plan, ledger);
        Assert.True(allocate);
        Assert.Equal(0, ledger.CreateAccountsBatchCalls);

        ledger.Posted = expected.ToDictionary(
            pair => pair.Key,
            pair => new PostedAmounts(CreditsPosted: pair.Value.Credit, DebitsPosted: pair.Value.Debit));
        var skip = await GenesisLedgerReplay.NeedsAllocationAsync(plan, ledger);
        Assert.False(skip);
        Assert.Equal(0, ledger.CreateAccountsBatchCalls);

        ledger.Posted = new Dictionary<AccountId, PostedAmounts>
        {
            [AccountId.From(SystemEntityIds.BigBang, new LedgerId(1))] =
                new PostedAmounts(CreditsPosted: UInt128.Zero, DebitsPosted: new UInt128(0, 100)),
        };
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => GenesisLedgerReplay.NeedsAllocationAsync(plan, ledger));
        Assert.Equal(0, ledger.CreateAccountsBatchCalls);
    }

    [Fact]
    public async Task NeedsAllocation_logs_skip_via_callback()
    {
        var plan = SamplePlan();
        var expected = GenesisLedgerReplay.ExpectedPostings(plan);
        var ledger = new FakeLedger
        {
            Posted = expected.ToDictionary(
                pair => pair.Key,
                pair => new PostedAmounts(CreditsPosted: pair.Value.Credit, DebitsPosted: pair.Value.Debit)),
        };
        var log = new List<string>();

        var result = await GenesisLedgerReplay.NeedsAllocationAsync(plan, ledger, log.Add);

        Assert.False(result);
        Assert.Contains(log, line => line.Contains("skipped", StringComparison.Ordinal));
    }

    private sealed class FakeLedger : ILedgerService
    {
        public Dictionary<AccountId, PostedAmounts> Posted { get; set; } = [];
        public int CreateAccountsBatchCalls { get; private set; }

        public UInt128 NextTransferId() => UInt128.One;
        public Task ConvertSubstanceAsync(EntityId debitEntity, LedgerId debitLedger, EntityId creditEntity, LedgerId creditLedger, QuantumMass amount, string? idempotencyKey = null, QuantumMass entropyDust = default) => Task.CompletedTask;
        public Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId) => Task.CompletedTask;
        public Task CreateSystemAccountAsync(EntityId entityId, LedgerId ledgerId) => Task.CompletedTask;
        public Task TransferAsync(AccountId debitAccount, AccountId creditAccount, QuantumMass amount, UInt128 transferId) => Task.CompletedTask;
        public Task TransferBatchLinkedAsync(IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers, bool linked = true) => Task.CompletedTask;
        public Task<PostedAmounts> GetPostedAsync(AccountId accountId) =>
            Task.FromResult(Posted.GetValueOrDefault(accountId, new PostedAmounts(UInt128.Zero, UInt128.Zero)));
        public Task<IReadOnlyDictionary<AccountId, PostedAmounts>> GetPostedBatchAsync(IReadOnlyList<AccountId> accountIds) =>
            Task.FromResult<IReadOnlyDictionary<AccountId, PostedAmounts>>(
                Posted.Where(pair => accountIds.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));
        public Task<QuantumMass> GetBalanceAsync(AccountId accountId) => Task.FromResult(QuantumMass.Zero);
        public Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(IReadOnlyList<AccountId> accountIds) =>
            Task.FromResult<IReadOnlyDictionary<AccountId, QuantumMass>>(
                accountIds.Distinct().ToDictionary(id => id, _ => QuantumMass.Zero));
        public Task CreateAccountsBatchAsync(IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts)
        {
            CreateAccountsBatchCalls++;
            return Task.CompletedTask;
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
