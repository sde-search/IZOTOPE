using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Mechanics;

namespace Izotope.Server.Tests;

/// <summary>Откат эффектов без PostgreSQL: порядок, ошибки отката и стабильные ключи.</summary>
public class EffectRollbackTests
{
    [Fact]
    public async Task Third_effect_failure_rolls_back_first_two_reverse_and_keeps_original_exception()
    {
        var applied = new List<string>();
        var rolledBack = new List<string>();
        var first = new RecordingHandler(typeof(SetStateEffect), "first", applied, rolledBack);
        var second = new RecordingHandler(typeof(EmitEventEffect), "second", applied, rolledBack, throwOnRollback: true);
        var third = new ThrowingHandler(typeof(DeleteEntityEffect), "third", applied);
        var executor = new EffectExecutor([first, second, third]);
        var effects = new MechanicEffect[]
        {
            new SetStateEffect(new EntityId(10), "test", "{}"),
            new EmitEventEffect("test", "event", null),
            new DeleteEntityEffect(new EntityId(11)),
        };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => executor.ExecuteAsync(effects, new EffectContext()));

        Assert.Equal("boom", error.Message);
        Assert.Equal(["first", "second", "third"], applied);
        Assert.Equal(["second", "first"], rolledBack);
        var rollbackErrors = Assert.IsType<List<string>>(error.Data["rollback"]);
        Assert.Single(rollbackErrors);
        Assert.Contains("EmitEventEffect", rollbackErrors[0]);
        Assert.Contains("rollback boom", rollbackErrors[0]);
    }

    [Fact]
    public async Task Convert_rollback_keys_are_unique_per_effect_without_idempotency_key()
    {
        var ledger = new RecordingLedger();
        var handler = new ConvertSubstanceEffectHandler();
        var context = new EffectContext { Ledger = ledger };
        var first = new ConvertSubstanceEffect(
            new EntityId(10), new LedgerId(101), new LedgerId(216), new UInt128(0, 5));
        var second = new ConvertSubstanceEffect(
            new EntityId(10), new LedgerId(101), new LedgerId(216), new UInt128(0, 5));

        await handler.ApplyAsync(first, context, default);
        await handler.ApplyAsync(second, context, default);

        Assert.True(context.ConvertRollbackKeys.ContainsKey(first));
        Assert.True(context.ConvertRollbackKeys.ContainsKey(second));
        Assert.NotEqual(context.ConvertRollbackKeys[first], context.ConvertRollbackKeys[second]);

        await handler.RollbackAsync(first, context, default);
        var firstKey = ledger.ConvertKeys[^1];
        Assert.Equal(context.ConvertRollbackKeys[first], firstKey);
        Assert.Equal("convert:rollback:", firstKey[..(firstKey.LastIndexOf(':') + 1)]);

        // Повторный откат того же эффекта использует тот же ключ.
        await handler.RollbackAsync(first, context, default);
        Assert.Equal(firstKey, ledger.ConvertKeys[^1]);
    }

    [Fact]
    public async Task Transfer_rollback_uses_stable_reverse_id()
    {
        var ledger = new RecordingLedger();
        var handler = new TransferEffectHandler();
        var context = new EffectContext { Ledger = ledger };
        var effect = new TransferEffect(
            AccountId.From(new EntityId(1001), new LedgerId(101)),
            AccountId.From(SystemEntityIds.CraftEscrow, new LedgerId(101)),
            new LedgerId(101),
            new UInt128(0, 7));

        await handler.ApplyAsync(effect, context, default);
        Assert.Single(context.AppliedTransferIds[effect]);
        var forwardId = ledger.TransferIds[^1];

        await handler.RollbackAsync(effect, context, default);
        var firstRollbackId = ledger.TransferIds[^1];
        Assert.NotEqual(forwardId, firstRollbackId);

        await handler.RollbackAsync(effect, context, default);
        Assert.Equal(firstRollbackId, ledger.TransferIds[^1]);
    }

    private sealed class RecordingHandler : IEffectHandler
    {
        private readonly string _name;
        private readonly List<string> _applied;
        private readonly List<string> _rolledBack;
        private readonly bool _throwOnRollback;

        public RecordingHandler(
            Type type,
            string name,
            List<string> applied,
            List<string> rolledBack,
            bool throwOnRollback = false)
        {
            EffectType = type;
            _name = name;
            _applied = applied;
            _rolledBack = rolledBack;
            _throwOnRollback = throwOnRollback;
        }

        public Type EffectType { get; }

        public Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _applied.Add(_name);
            return Task.CompletedTask;
        }

        public Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _rolledBack.Add(_name);
            if (_throwOnRollback)
                throw new InvalidOperationException("rollback boom");
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingHandler : IEffectHandler
    {
        private readonly string _name;
        private readonly List<string> _applied;

        public ThrowingHandler(Type type, string name, List<string> applied)
        {
            EffectType = type;
            _name = name;
            _applied = applied;
        }

        public Type EffectType { get; }

        public Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _applied.Add(_name);
            throw new InvalidOperationException("boom");
        }

        public Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct) =>
            Task.CompletedTask;
    }

    private sealed class RecordingLedger : ILedgerService
    {
        private ulong _seq;
        public List<string> ConvertKeys { get; } = [];
        public List<UInt128> TransferIds { get; } = [];

        public UInt128 NextTransferId() => new(0, ++_seq);

        public Task ConvertSubstanceAsync(
            EntityId debitEntity,
            LedgerId debitLedger,
            EntityId creditEntity,
            LedgerId creditLedger,
            QuantumMass amount,
            string? idempotencyKey = null,
            QuantumMass entropyDust = default)
        {
            ConvertKeys.Add(idempotencyKey ?? "");
            return Task.CompletedTask;
        }

        public Task CreateAccountAsync(EntityId entityId, LedgerId ledgerId) => Task.CompletedTask;
        public Task CreateSystemAccountAsync(EntityId entityId, LedgerId ledgerId) => Task.CompletedTask;
        public Task TransferAsync(AccountId debitAccount, AccountId creditAccount, QuantumMass amount, UInt128 transferId) =>
            Task.CompletedTask;

        public Task TransferBatchLinkedAsync(
            IReadOnlyList<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)> transfers,
            bool linked = true)
        {
            TransferIds.AddRange(transfers.Select(transfer => transfer.TransferId));
            return Task.CompletedTask;
        }

        public Task<PostedAmounts> GetPostedAsync(AccountId accountId) =>
            throw new NotSupportedException();
        public Task<IReadOnlyDictionary<AccountId, PostedAmounts>> GetPostedBatchAsync(IReadOnlyList<AccountId> accountIds) =>
            throw new NotSupportedException();
        public Task<QuantumMass> GetBalanceAsync(AccountId accountId) =>
            throw new NotSupportedException();
        public Task<IReadOnlyDictionary<AccountId, QuantumMass>> GetBalancesAsync(IReadOnlyList<AccountId> accountIds) =>
            throw new NotSupportedException();
        public Task CreateAccountsBatchAsync(IReadOnlyList<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> accounts) =>
            Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
