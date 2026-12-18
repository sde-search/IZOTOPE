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
        context.AppliedTransferIds[batchEffect] = batch.Select(entry => entry.TransferId).ToList();
    }

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not TransferBatchEffect batchEffect || context.Ledger == null)
            return;
        var ledger = context.Ledger;

        var active = batchEffect.Transfers
            .Where(transfer => transfer.Amount > UInt128.Zero)
            .ToList();
        if (active.Count == 0)
            return;
        if (!context.AppliedTransferIds.TryGetValue(batchEffect, out var forwardIds) || forwardIds.Count != active.Count)
            return;

        // Обратная пачка получает стабильные id от прямых, поэтому повторный откат идемпотентен.
        var batch = active
            .Select((transfer, index) => (
                transfer.To,
                transfer.From,
                new QuantumMass(transfer.Amount),
                DeterministicTransferId.FromKey($"rollback:{forwardIds[index]}", (uint)index)))
            .ToList();

        await ledger.TransferBatchLinkedAsync(batch, linked: true);
    }

    private static Task EnsureAccountAsync(ILedgerService ledger, EntityId entity, LedgerId asset) =>
        entity.Value < SystemEntityIds.FirstEntityId
            ? ledger.CreateSystemAccountAsync(entity, asset)
            : ledger.CreateAccountAsync(entity, asset);
}
