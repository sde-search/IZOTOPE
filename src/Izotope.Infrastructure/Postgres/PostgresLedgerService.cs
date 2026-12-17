using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Postgres-леджер ветки feature/cursor-postgres-ledger: авторитативные балансы
/// в ledger_accounts (NUMERIC(39,0)), проводки — в ledger_transfers.
/// </summary>
public sealed class PostgresLedgerService : ILedgerService
{
    private readonly PostgresLedgerAccountStore _accounts;
    private readonly PostgresLedgerTransferStore _transfers;
    private readonly ulong _idHighPrefix = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private ulong _idSeq;

    public PostgresLedgerService(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        _accounts = new PostgresLedgerAccountStore(connectionString);
        _transfers = new PostgresLedgerTransferStore(connectionString);
    }

    public UInt128 NextTransferId() => new(_idHighPrefix, Interlocked.Increment(ref _idSeq));

    public async Task ConvertSubstanceAsync(
        EntityId debitEntity,
        LedgerId debitLedger,
        EntityId creditEntity,
        LedgerId creditLedger,
        QuantumMass amount,
        string? idempotencyKey = null)
    {
        if (amount.Value == UInt128.Zero) return;

        var debitTransferId = string.IsNullOrWhiteSpace(idempotencyKey)
            ? NextTransferId()
            : DeterministicTransferId.FromKey(idempotencyKey, 0);
        var creditTransferId = string.IsNullOrWhiteSpace(idempotencyKey)
            ? NextTransferId()
            : DeterministicTransferId.FromKey(idempotencyKey, 1);

        await _accounts.CreateAccountAsync(creditEntity, creditLedger);
        await _transfers.TransferBatchLinkedAsync([
            (AccountId.From(debitEntity, debitLedger),
             AccountId.From(SystemEntityIds.SynthesisVault, debitLedger),
             amount, debitTransferId),
            (AccountId.From(SystemEntityIds.SynthesisMint, creditLedger),
             AccountId.From(creditEntity, creditLedger),
             amount, creditTransferId),
        ]);
    }

    public Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId) =>
        _accounts.CreateAccountAsync(entityId, ledgerId);

    public Task CreateSystemAccountAsync(EntityId entityId, LedgerId ledgerId) =>
        _accounts.CreateSystemAccountAsync(entityId, ledgerId);

    public Task CreateAccountsBatchAsync(
        IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts) =>
        _accounts.CreateAccountsBatchAsync(accounts);

    public Task TransferAsync(
        AccountId debitAccount,
        AccountId creditAccount,
        QuantumMass amount,
        UInt128 transferId) =>
        _transfers.TransferAsync(debitAccount, creditAccount, amount, transferId);

    public Task TransferBatchLinkedAsync(
        IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers,
        bool linked = true) =>
        _transfers.TransferBatchLinkedAsync(transfers);

    public Task<PostedAmounts> GetPostedAsync(AccountId accountId) =>
        _accounts.GetPostedAsync(accountId);

    public Task<IReadOnlyDictionary<AccountId, PostedAmounts>> GetPostedBatchAsync(
        IReadOnlyList<AccountId> accountIds) =>
        _accounts.GetPostedBatchAsync(accountIds);

    public Task<QuantumMass> GetBalanceAsync(AccountId accountId) =>
        _accounts.GetBalanceAsync(accountId);

    public Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(
        IReadOnlyList<AccountId> accountIds) =>
        _accounts.GetBalancesAsync(accountIds);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
