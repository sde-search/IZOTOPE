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

    public TigerBeetleLedgerService(string address, uint clusterId = 0)
    {
        _client = new TB.Client(new UInt128(0, clusterId), [address]);
    }

    /// <summary>
    /// Создаёт счёт для указанной сущности и леджера вещества.
    /// </summary>
    public async Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId)
    {
        var accountId = AccountId.From(entityId, ledgerId);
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
                    $"Failed to create account for entity {entityId}, ledger {ledgerId}: {result.Status}");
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

    /// <summary>
    /// Выполняет батч переводов. Доступны в двух режимах:
    /// 1. linked = true: атомарная цепочка, ВСЕ переводы должны быть в одном LedgerId.
    /// 2. linked = false: каждый перевод независим, Ledger определяется из своего счёта.
    /// </summary>
    public async Task TransferBatchLinkedAsync(
        IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers,
        bool linked = true)
    {
        if (transfers.Count == 0) return;

        var tbTransfers = new TB.Transfer[transfers.Count];
        for (var i = 0; i < transfers.Count; i++)
        {
            var (debit, credit, amount, transferId) = transfers[i];
            var flag = linked && i < transfers.Count - 1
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
    /// Возвращает баланс счёта.
    /// </summary>
    public async Task<QuantumMass> GetBalanceAsync(AccountId accountId)
    {
        var results = await _client.LookupAccountsAsync(new[] { accountId.Value });

        if (results.Length == 0)
            return QuantumMass.Zero;

        var account = results[0];
        return new QuantumMass(account.CreditsPosted - account.DebitsPosted);
    }

    /// <summary>
    /// Возвращает балансы нескольких счетов одной пачкой.
    /// </summary>
    public async Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(
        IReadOnlyList<AccountId> accountIds)
    {
        var ids = accountIds.Select(a => a.Value).ToArray();
        var results = await _client.LookupAccountsAsync(ids);

        var dict = new Dictionary<AccountId, QuantumMass>();
        for (var i = 0; i < results.Length && i < accountIds.Count; i++)
        {
            var account = results[i];
            dict[accountIds[i]] = new QuantumMass(account.CreditsPosted - account.DebitsPosted);
        }

        return dict;
    }

    /// <summary>
    /// Создаёт несколько счетов одной пачкой.
    /// </summary>
    public async Task CreateAccountsBatchAsync(
        IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts)
    {
        if (accounts.Count == 0) return;

        var tbAccounts = new TB.Account[accounts.Count];
        for (var i = 0; i < accounts.Count; i++)
        {
            var (entityId, ledgerId, isSystem) = accounts[i];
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

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}