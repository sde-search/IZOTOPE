using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Перевод в леджер атомарной цепочкой.</summary>
public sealed class TransferEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(TransferEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not TransferEffect transfer)
            throw new ArgumentException("Ожидался TransferEffect.", nameof(effect));
        var ledger = context.Ledger ?? throw new InvalidOperationException("Леджер не подключён.");
        if (transfer.Amount == UInt128.Zero)
            return;

        await ledger.CreateAccountAsync(transfer.From.GetEntityId(), transfer.Asset);
        await ledger.CreateAccountAsync(transfer.To.GetEntityId(), transfer.Asset);
        await ledger.TransferBatchLinkedAsync([
            (transfer.From, transfer.To, new QuantumMass(transfer.Amount), ledger.NextTransferId())
        ], linked: true);
    }

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not TransferEffect transfer || context.Ledger == null || transfer.Amount == UInt128.Zero)
            return;
        await context.Ledger.TransferBatchLinkedAsync([
            (transfer.To, transfer.From, new QuantumMass(transfer.Amount), context.Ledger.NextTransferId())
        ], linked: true);
    }
}
