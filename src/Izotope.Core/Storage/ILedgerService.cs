using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Storage;

/// <summary>
/// Абстракция леджера вещества: TigerBeetle на основной линии, PostgreSQL на ветке postgres-ledger.
/// </summary>
public interface ILedgerService : IAsyncDisposable
{
    UInt128 NextTransferId();
    Task ConvertSubstanceAsync(EntityId debitEntity, LedgerId debitLedger, EntityId creditEntity, LedgerId creditLedger, QuantumMass amount, string? idempotencyKey = null, QuantumMass entropyDust = default);
    Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId);
    Task CreateSystemAccountAsync(EntityId entityId, LedgerId ledgerId);
    Task TransferAsync(AccountId debitAccount, AccountId creditAccount, QuantumMass amount, UInt128 transferId);
    Task TransferBatchLinkedAsync(IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers, bool linked = true);
    Task<PostedAmounts> GetPostedAsync(AccountId accountId);
    Task<IReadOnlyDictionary<AccountId, PostedAmounts>> GetPostedBatchAsync(IReadOnlyList<AccountId> accountIds);
    Task<QuantumMass> GetBalanceAsync(AccountId accountId);
    Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(IReadOnlyList<AccountId> accountIds);
    Task CreateAccountsBatchAsync(IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts);
}