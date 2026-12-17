using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Npgsql;
using NpgsqlTypes;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Атомарные пачки переводов Postgres-леджера.</summary>
internal sealed class PostgresLedgerTransferStore
{
    private readonly string _connectionString;

    public PostgresLedgerTransferStore(string connectionString)
    {
        _connectionString = connectionString;
    }

    public Task TransferAsync(
        AccountId debitAccount,
        AccountId creditAccount,
        QuantumMass amount,
        UInt128 transferId) =>
        TransferBatchLinkedAsync([(debitAccount, creditAccount, amount, transferId)]);

    public async Task TransferBatchLinkedAsync(
        IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers)
    {
        var items = new List<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)>(
            transfers.Count);
        foreach (var transfer in transfers)
        {
            if (transfer.Amount.Value == UInt128.Zero) continue;
            if (transfer.Debit.GetLedgerId() != transfer.Credit.GetLedgerId())
            {
                throw new InvalidOperationException(
                    $"Transfer accounts must use the same ledger: debit {transfer.Debit}, credit {transfer.Credit}.");
            }

            items.Add(transfer);
        }

        if (items.Count == 0) return;

        var transferIds = items.Select(x => x.TransferId.ToString()).ToArray();
        if (transferIds.Distinct(StringComparer.Ordinal).Count() != transferIds.Length)
            throw new InvalidOperationException("Transfer batch contains duplicate transfer ids.");

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            var creditAccounts = new HashSet<UInt128>();
            var allAccounts = new HashSet<UInt128>();
            foreach (var item in items)
            {
                allAccounts.Add(item.Debit.Value);
                allAccounts.Add(item.Credit.Value);
                creditAccounts.Add(item.Credit.Value);
            }

            // Блокируем счета в порядке account_id, чтобы исключить взаимоблокировки.
            foreach (var accountValue in allAccounts.OrderBy(x => x))
            {
                if (await LockAccountAsync(conn, tx, accountValue)) continue;
                if (!creditAccounts.Contains(accountValue)) continue;

                var account = new AccountId(accountValue);
                var isSystem = PostgresLedgerAccountStore.IsSystemEntity(accountValue);
                await using (var insertCmd = PostgresLedgerAccountStore.BuildInsertAccountCommand(
                    conn, tx, account, account.GetEntityId(), account.GetLedgerId(), isSystem))
                {
                    if (await insertCmd.ExecuteNonQueryAsync() == 0)
                        await LockAccountAsync(conn, tx, accountValue);
                }
            }

            // Повторную проверку делаем после блокировки: параллельная пачка с теми же id
            // успеет закоммититься, и мы вернём успех вместо конфликта вставки.
            var existingCount = await CountExistingTransfersAsync(conn, tx, transferIds);
            if (existingCount == transferIds.Length)
            {
                await tx.CommitAsync();
                return;
            }

            if (existingCount > 0)
            {
                throw new InvalidOperationException(
                    $"Transfer batch is partially applied: {existingCount} of {transferIds.Length} transfer ids already exist.");
            }

            foreach (var (debit, credit, amount, transferId) in items)
                await ApplyTransferAsync(conn, tx, debit, credit, amount, transferId);

            await tx.CommitAsync();
        }
        catch
        {
            await PostgresLedgerAccountStore.RollbackAsync(tx);
            throw;
        }
    }

    private static async Task ApplyTransferAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        AccountId debit,
        AccountId credit,
        QuantumMass amount,
        UInt128 transferId)
    {
        var ledger = unchecked((int)debit.GetLedgerId().Value);
        var amountText = amount.Value.ToString();

        await using (var insertTransfer = new NpgsqlCommand(
            """
            INSERT INTO ledger_transfers
                (transfer_id, debit_account_id, credit_account_id, ledger_id, amount)
            VALUES
                (CAST(@transfer_id AS NUMERIC(39,0)),
                 CAST(@debit_account_id AS NUMERIC(39,0)),
                 CAST(@credit_account_id AS NUMERIC(39,0)),
                 @ledger_id,
                 CAST(@amount AS NUMERIC(39,0)))
            ON CONFLICT (transfer_id) DO NOTHING
            """, conn, tx))
        {
            insertTransfer.Parameters.AddWithValue("transfer_id", transferId.ToString());
            insertTransfer.Parameters.AddWithValue("debit_account_id", debit.Value.ToString());
            insertTransfer.Parameters.AddWithValue("credit_account_id", credit.Value.ToString());
            insertTransfer.Parameters.AddWithValue("ledger_id", ledger);
            insertTransfer.Parameters.AddWithValue("amount", amountText);
            if (await insertTransfer.ExecuteNonQueryAsync() == 0)
                throw new InvalidOperationException($"Transfer {transferId} conflict: id already exists.");
        }

        await using (var debitCmd = new NpgsqlCommand(
            """
            UPDATE ledger_accounts
            SET debits = debits + CAST(@amount AS NUMERIC(39,0))
            WHERE account_id = CAST(@debit_account_id AS NUMERIC(39,0))
              AND (is_system OR credits - debits >= CAST(@amount AS NUMERIC(39,0)))
            """, conn, tx))
        {
            debitCmd.Parameters.AddWithValue("debit_account_id", debit.Value.ToString());
            debitCmd.Parameters.AddWithValue("amount", amountText);
            if (await debitCmd.ExecuteNonQueryAsync() == 0)
            {
                throw new InvalidOperationException(
                    $"Transfer failed: insufficient balance or missing debit account {debit}.");
            }
        }

        await using (var creditCmd = new NpgsqlCommand(
            """
            UPDATE ledger_accounts
            SET credits = credits + CAST(@amount AS NUMERIC(39,0))
            WHERE account_id = CAST(@credit_account_id AS NUMERIC(39,0))
            """, conn, tx))
        {
            creditCmd.Parameters.AddWithValue("credit_account_id", credit.Value.ToString());
            creditCmd.Parameters.AddWithValue("amount", amountText);
            if (await creditCmd.ExecuteNonQueryAsync() == 0)
                throw new InvalidOperationException($"Transfer failed: missing credit account {credit}.");
        }
    }

    private static async Task<int> CountExistingTransfersAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string[] transferIds)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*)::int
            FROM ledger_transfers
            WHERE transfer_id IN (
                SELECT CAST(x AS NUMERIC(39,0)) FROM unnest(CAST(@ids AS text[])) AS x)
            """, conn, tx);
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = transferIds,
        });
        var result = await cmd.ExecuteScalarAsync();
        return result is int count ? count : Convert.ToInt32(result);
    }

    private static async Task<bool> LockAccountAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        UInt128 accountValue)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT 1
            FROM ledger_accounts
            WHERE account_id = CAST(@account_id AS NUMERIC(39,0))
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("account_id", accountValue.ToString());
        var result = await cmd.ExecuteScalarAsync();
        return result != null && result != DBNull.Value;
    }
}
