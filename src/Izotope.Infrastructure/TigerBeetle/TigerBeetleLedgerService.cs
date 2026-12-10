using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using TB = TigerBeetle;

namespace Izotope.Infrastructure.TigerBeetle;

/// <summary>
/// Сервис для работы с TigerBeetle-леджером.
/// Создаёт счета, выполняет переводы и читает балансы,
/// используя доменные типы (EntityId, LedgerId, AccountId, QuantumMass).
/// </summary>
public sealed class TigerBeetleLedgerService : IAsyncDisposable
{
    private readonly TB.Client _client;
    private readonly ulong _idHighPrefix = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private ulong _idSeq;

    public TigerBeetleLedgerService(string address, uint clusterId = 0)
    {
        _client = new TB.Client(new UInt128(0, clusterId), [address]);
    }

    /// <summary>
    /// Единый потокобезопасный генератор уникальных 128-битных TransferId.
    /// </summary>
    public UInt128 NextTransferId() => new(_idHighPrefix, Interlocked.Increment(ref _idSeq));

    /// <summary>
    /// Атомарная конвертация вещества через SYNTHESIS_VAULT / SYNTHESIS_MINT с флагом TransferFlags.Linked:
    /// debitEntity (debitLedger) → SYNTHESIS_VAULT и SYNTHESIS_MINT → creditEntity (creditLedger).
    /// При нехватке баланса откатывается вся цепочка целиком.
    /// При передаче idempotencyKey формирует детерминированные TransferId, защищая от двойного списания при повторах.
    /// </summary>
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

        await CreateAccountAsync(creditEntity, creditLedger);
        await TransferBatchLinkedAsync([
            (AccountId.From(debitEntity, debitLedger),
             AccountId.From(SystemEntityIds.SynthesisVault, debitLedger),
             amount, debitTransferId),
            (AccountId.From(SystemEntityIds.SynthesisMint, creditLedger),
             AccountId.From(creditEntity, creditLedger),
             amount, creditTransferId),
        ], linked: true);
    }

    /// <summary>
    /// Создаёт счёт для указанной сущности и леджера вещества.
    /// </summary>
    public async Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId) =>
        await CreateAccountAsync(AccountId.From(entityId, ledgerId), ledgerId);

    public async Task CreateAccountAsync(AccountId accountId, LedgerId ledgerId)
    {
        var tbAccount = new TB.Account
        {
            Id = accountId.Value,
            Ledger = ledgerId.Value,
            Code = 1,
            Flags = TB.AccountFlags.DebitsMustNotExceedCredits,
        };

        var results = await _client.CreateAccountsAsync(new[] { tbAccount });
        foreach (var result in results)
        {
            if (result.Status != TB.CreateAccountStatus.Created && result.Status != TB.CreateAccountStatus.Exists)
            {
                throw new InvalidOperationException(
                    $"Failed to create account {accountId}, ledger {ledgerId}: {result.Status}");
            }
        }
    }

    /// <summary>
    /// Создаёт счёт без лимитов (для системных счетов эмиссии).
    /// </summary>
    public async Task CreateSystemAccountAsync(EntityId entityId, LedgerId ledgerId)
    {
        var accountId = AccountId.From(entityId, ledgerId);
        var tbAccount = new TB.Account
        {
            Id = accountId.Value,
            Ledger = ledgerId.Value,
            Code = 1,
            Flags = TB.AccountFlags.None,
        };

        var results = await _client.CreateAccountsAsync(new[] { tbAccount });
        foreach (var result in results)
        {
            if (result.Status != TB.CreateAccountStatus.Created && result.Status != TB.CreateAccountStatus.Exists)
            {
                throw new InvalidOperationException(
                    $"Failed to create system account for entity {entityId}, ledger {ledgerId}: {result.Status}");
            }
        }
    }

    /// <summary>
    /// Извлекает LedgerId из младших 32 бит AccountId.
    /// </summary>
    private static uint ExtractLedger(UInt128 accountId)
    {
        return (uint)(accountId & uint.MaxValue);
    }

    /// <summary>
    /// Выполняет единичный перевод.
    /// Ledger определяется автоматически из AccountId счётчика.
    /// </summary>
    public async Task TransferAsync(
        AccountId debitAccount,
        AccountId creditAccount,
        QuantumMass amount,
        UInt128 transferId)
    {
        var ledger = ExtractLedger(debitAccount.Value);
        var transfer = new TB.Transfer
        {
            Id = transferId,
            DebitAccountId = debitAccount.Value,
            CreditAccountId = creditAccount.Value,
            Amount = amount.Value,
            Ledger = ledger,
            Code = 1,
            Flags = TB.TransferFlags.None,
        };

        var results = await _client.CreateTransfersAsync(new[] { transfer });
        foreach (var result in results)
        {
            if (result.Status != TB.CreateTransferStatus.Created
                && result.Status != TB.CreateTransferStatus.Exists)
            {
                throw new InvalidOperationException(
                    $"Transfer failed from {debitAccount} to {creditAccount}, amount {amount}: {result.Status}");
            }
        }
    }

    private const int MaxBatchSize = 4_000;

    /// <summary>
    /// Выполняет батч переводов. Доступны в двух режимах:
    /// 1. linked = true: атомарная цепочка, ВСЕ переводы должны быть в одном LedgerId.
    /// 2. linked = false: каждый перевод независим, батч автоматически режется на чанки по 4000.
    /// </summary>
    public async Task TransferBatchLinkedAsync(
        IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers,
        bool linked = true)
    {
        if (transfers.Count == 0) return;

        if (linked)
        {
            await SendTransferChunkAsync(transfers, 0, transfers.Count, linked: true);
            return;
        }

        for (var offset = 0; offset < transfers.Count; offset += MaxBatchSize)
        {
            var count = Math.Min(MaxBatchSize, transfers.Count - offset);
            await SendTransferChunkAsync(transfers, offset, count, linked: false);
        }
    }

    private async Task SendTransferChunkAsync(
        IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers,
        int offset,
        int count,
        bool linked)
    {
        var tbTransfers = new TB.Transfer[count];
        for (var i = 0; i < count; i++)
        {
            var (debit, credit, amount, transferId) = transfers[offset + i];
            var flag = linked && i < count - 1
                ? TB.TransferFlags.Linked
                : TB.TransferFlags.None;

            tbTransfers[i] = new TB.Transfer
            {
                Id = transferId,
                DebitAccountId = debit.Value,
                CreditAccountId = credit.Value,
                Amount = amount.Value,
                Ledger = ExtractLedger(debit.Value),
                Code = 1,
                Flags = flag,
            };
        }

        var results = await _client.CreateTransfersAsync(tbTransfers);
        foreach (var result in results)
        {
            if (result.Status != TB.CreateTransferStatus.Created
                && result.Status != TB.CreateTransferStatus.Exists)
            {
                throw new InvalidOperationException(
                    $"Linked transfer batch failed: {result.Status}");
            }
        }
    }

    /// <summary>
    /// Кредит и дебет счёта по отдельности. Нужны, чтобы не принимать
    /// беззнаковую разность при перерасходе за настоящий баланс.
    /// </summary>
    public async Task<PostedAmounts> GetPostedAsync(AccountId accountId)
    {
        var results = await _client.LookupAccountsAsync(new[] { accountId.Value });
        if (results.Length == 0)
            return new PostedAmounts(UInt128.Zero, UInt128.Zero);

        var account = results[0];
        return new PostedAmounts(account.CreditsPosted, account.DebitsPosted);
    }

    /// <summary>
    /// Возвращает кредиты и дебеты для списка счетов чанками по 4000.
    /// </summary>
    public async Task<IReadOnlyDictionary<AccountId, PostedAmounts>> GetPostedBatchAsync(
        IReadOnlyList<AccountId> accountIds)
    {
        var dict = new Dictionary<AccountId, PostedAmounts>(accountIds.Count);
        for (var offset = 0; offset < accountIds.Count; offset += MaxBatchSize)
        {
            var count = Math.Min(MaxBatchSize, accountIds.Count - offset);
            var ids = new UInt128[count];
            for (var i = 0; i < count; i++)
                ids[i] = accountIds[offset + i].Value;

            var results = await _client.LookupAccountsAsync(ids);
            foreach (var account in results)
                dict[new AccountId(account.Id)] = new PostedAmounts(account.CreditsPosted, account.DebitsPosted);
        }

        return dict;
    }

    /// <summary>
    /// Возвращает баланс счёта (безопасно, через PostedAmounts.Balance, без wrap-around).
    /// </summary>
    public async Task<QuantumMass> GetBalanceAsync(AccountId accountId)
    {
        var results = await _client.LookupAccountsAsync(new[] { accountId.Value });

        if (results.Length == 0)
            return QuantumMass.Zero;

        var account = results[0];
        var posted = new PostedAmounts(account.CreditsPosted, account.DebitsPosted);
        return new QuantumMass(posted.Balance);
    }

    /// <summary>
    /// Возвращает балансы нескольких счетов с разбивкой на чанки по MaxBatchSize.
    /// </summary>
    public async Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(
        IReadOnlyList<AccountId> accountIds)
    {
        var dict = new Dictionary<AccountId, QuantumMass>(accountIds.Count);
        for (var offset = 0; offset < accountIds.Count; offset += MaxBatchSize)
        {
            var count = Math.Min(MaxBatchSize, accountIds.Count - offset);
            var ids = new UInt128[count];
            for (var i = 0; i < count; i++)
                ids[i] = accountIds[offset + i].Value;

            var results = await _client.LookupAccountsAsync(ids);
            foreach (var account in results)
            {
                var posted = new PostedAmounts(account.CreditsPosted, account.DebitsPosted);
                dict[new AccountId(account.Id)] = new QuantumMass(posted.Balance);
            }
        }

        return dict;
    }

    /// <summary>
    /// Создаёт несколько счетов пачками по 4000.
    /// </summary>
    public async Task CreateAccountsBatchAsync(
        IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts)
    {
        if (accounts.Count == 0) return;

        for (var offset = 0; offset < accounts.Count; offset += MaxBatchSize)
        {
            var count = Math.Min(MaxBatchSize, accounts.Count - offset);
            var tbAccounts = new TB.Account[count];
            for (var i = 0; i < count; i++)
            {
                var (entityId, ledgerId, isSystem) = accounts[offset + i];
                tbAccounts[i] = new TB.Account
                {
                    Id = AccountId.From(entityId, ledgerId).Value,
                    Ledger = ledgerId.Value,
                    Code = 1,
                    Flags = isSystem
                        ? TB.AccountFlags.None
                        : TB.AccountFlags.DebitsMustNotExceedCredits,
                };
            }

            var results = await _client.CreateAccountsAsync(tbAccounts);
            foreach (var result in results)
            {
                if (result.Status != TB.CreateAccountStatus.Created && result.Status != TB.CreateAccountStatus.Exists)
                {
                    throw new InvalidOperationException(
                        $"Batch account creation failed: {result.Status}");
                }
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}