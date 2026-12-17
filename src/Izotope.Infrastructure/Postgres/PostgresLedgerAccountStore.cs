using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Npgsql;
using NpgsqlTypes;

namespace Izotope.Infrastructure.Postgres;

/// <summary>Счета и чтение проводок Postgres-леджера.</summary>
internal sealed class PostgresLedgerAccountStore
{
    private readonly string _connectionString;

    public PostgresLedgerAccountStore(string connectionString)
    {
        _connectionString = connectionString;
    }

    public Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId) =>
        InsertAccountAsync(AccountId.From(entityId, ledgerId), entityId, ledgerId, isSystem: false);

    public Task CreateSystemAccountAsync(EntityId entityId, LedgerId ledgerId) =>
        InsertAccountAsync(AccountId.From(entityId, ledgerId), entityId, ledgerId, isSystem: true);

    public async Task CreateAccountsBatchAsync(
        IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts)
    {
        if (accounts.Count == 0) return;

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            foreach (var (entityId, ledgerId, isSystem) in accounts)
            {
                var accountId = AccountId.From(entityId, ledgerId);
                await using var cmd = BuildInsertAccountCommand(conn, tx, accountId, entityId, ledgerId, isSystem);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }
        catch
        {
            await RollbackAsync(tx);
            throw;
        }
    }

    public async Task<PostedAmounts> GetPostedAsync(AccountId accountId)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT credits::text, debits::text
            FROM ledger_accounts
            WHERE account_id = CAST(@account_id AS NUMERIC(39,0))
            """, conn);
        cmd.Parameters.AddWithValue("account_id", accountId.Value.ToString());

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return new PostedAmounts(UInt128.Zero, UInt128.Zero);

        return new PostedAmounts(
            UInt128.Parse(reader.GetString(0)),
            UInt128.Parse(reader.GetString(1)));
    }

    public async Task<IReadOnlyDictionary<AccountId, PostedAmounts>> GetPostedBatchAsync(
        IReadOnlyList<AccountId> accountIds)
    {
        var dict = new Dictionary<AccountId, PostedAmounts>(accountIds.Count);
        if (accountIds.Count == 0) return dict;

        var ids = accountIds.Select(id => id.Value.ToString()).ToArray();
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT account_id::text, credits::text, debits::text
            FROM ledger_accounts
            WHERE account_id IN (
                SELECT CAST(x AS NUMERIC(39,0)) FROM unnest(CAST(@ids AS text[])) AS x)
            """, conn);
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = ids,
        });

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var accountId = new AccountId(UInt128.Parse(reader.GetString(0)));
            dict[accountId] = new PostedAmounts(
                UInt128.Parse(reader.GetString(1)),
                UInt128.Parse(reader.GetString(2)));
        }

        return dict;
    }

    public async Task<QuantumMass> GetBalanceAsync(AccountId accountId)
    {
        var posted = await GetPostedAsync(accountId);
        return new QuantumMass(posted.Balance);
    }

    public async Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(
        IReadOnlyList<AccountId> accountIds)
    {
        var posted = await GetPostedBatchAsync(accountIds);
        var dict = new Dictionary<AccountId, QuantumMass>(accountIds.Count);
        foreach (var accountId in accountIds)
        {
            dict[accountId] = posted.TryGetValue(accountId, out var amounts)
                ? new QuantumMass(amounts.Balance)
                : QuantumMass.Zero;
        }

        return dict;
    }

    internal static NpgsqlCommand BuildInsertAccountCommand(
        NpgsqlConnection conn,
        NpgsqlTransaction? tx,
        AccountId accountId,
        EntityId entityId,
        LedgerId ledgerId,
        bool isSystem)
    {
        var cmd = new NpgsqlCommand(
            """
            INSERT INTO ledger_accounts (account_id, entity_id, ledger_id, is_system, debits, credits)
            VALUES (CAST(@account_id AS NUMERIC(39,0)), @entity_id, @ledger_id, @is_system, 0, 0)
            ON CONFLICT DO NOTHING
            """, conn, tx);
        cmd.Parameters.AddWithValue("account_id", accountId.Value.ToString());
        cmd.Parameters.AddWithValue("entity_id", unchecked((long)entityId.Value));
        cmd.Parameters.AddWithValue("ledger_id", unchecked((int)ledgerId.Value));
        cmd.Parameters.AddWithValue("is_system", isSystem);
        return cmd;
    }

    internal static bool IsSystemEntity(UInt128 accountValue) =>
        (accountValue >> 32) < SystemEntityIds.FirstEntityId;

    internal static async Task RollbackAsync(NpgsqlTransaction tx)
    {
        try
        {
            await tx.RollbackAsync();
        }
        catch
        {
            // Исходное исключение важнее ошибки отката.
        }
    }

    private async Task InsertAccountAsync(
        AccountId accountId,
        EntityId entityId,
        LedgerId ledgerId,
        bool isSystem)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = BuildInsertAccountCommand(conn, null, accountId, entityId, ledgerId, isSystem);
        await cmd.ExecuteNonQueryAsync();
    }
}
