using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Применяет пачку переводов одной Linked-цепочкой и откатывает обратной пачкой.</summary>
public sealed class TransferBatchEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(TransferBatchEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not TransferBatchEffect batchEffect)
            throw new ArgumentException("Ожидался TransferBatchEffect.", nameof(effect));
        var ledger = context.Ledger ?? throw new InvalidOperationException("Леджер не подключён.");

        var batch = new List<(AccountId Debit, AccountId Credit, QuantumMass Amount, UInt128 TransferId)>();
        foreach (var transfer in batchEffect.Transfers)
        {
            if (transfer.Amount == UInt128.Zero)
                continue;

            await EnsureAccountAsync(ledger, transfer.From.GetEntityId(), transfer.Asset);
            await EnsureAccountAsync(ledger, transfer.To.GetEntityId(), transfer.Asset);
            batch.Add((
                transfer.From,
                transfer.To,
                new QuantumMass(transfer.Amount),
                ledger.NextTransferId()));
        }

        if (batch.Count == 0)
            return;

        await ledger.TransferBatchLinkedAsync(batch, linked: true);
    }

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not TransferBatchEffect batchEffect || context.Ledger == null)
            return;
        var ledger = context.Ledger;

        var batch = batchEffect.Transfers
            .Where(transfer => transfer.Amount > UInt128.Zero)
            .Select(transfer => (
                transfer.To,
                transfer.From,
                new QuantumMass(transfer.Amount),
                ledger.NextTransferId()))
            .ToList();
        if (batch.Count == 0)
            return;

        await ledger.TransferBatchLinkedAsync(batch, linked: true);
    }

    private static Task EnsureAccountAsync(ILedgerService ledger, EntityId entity, LedgerId asset) =>
        entity.Value < SystemEntityIds.FirstEntityId
            ? ledger.CreateSystemAccountAsync(entity, asset)
            : ledger.CreateAccountAsync(entity, asset);
}
