using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Создаёт сущность, её счета и переводит компоненты со строителя одной Linked-цепочкой.</summary>
public sealed class BuildEntityEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(BuildEntityEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not BuildEntityEffect build)
            throw new ArgumentException("Ожидался BuildEntityEffect.", nameof(effect));
        var world = context.World ?? throw new InvalidOperationException("PostgreSQL не подключён.");
        var ledger = context.Ledger ?? throw new InvalidOperationException("Леджер не подключён.");

        var entityId = await world.AllocateEntityIdAsync(ct);
        var plan = BuildEntityPlanner.Create(build, entityId);
        var built = new EntityId((ulong)entityId);
        var source = build.ComponentsFrom ?? build.Builder;

        await world.BulkInsertAsync([plan.Entity], ct);
        context.CreatedEntities[effect] = entityId;

        try
        {
            foreach (var transfer in plan.Transfers)
            {
                await CreateAccountAsync(ledger, source, transfer.Ledger);
                await ledger.CreateAccountAsync(built, transfer.Ledger);
            }

            var batch = plan.Transfers
                .Select(transfer => (
                    AccountId.From(source, transfer.Ledger),
                    AccountId.From(built, transfer.Ledger),
                    new QuantumMass(transfer.Amount),
                    ledger.NextTransferId()))
                .ToList();
            await ledger.TransferBatchLinkedAsync(batch, linked: true);
        }
        catch
        {
            await world.DeleteEntityAsync(entityId, ct);
            context.CreatedEntities.Remove(effect);
            throw;
        }
    }

    private static Task CreateAccountAsync(
        ILedgerService ledger,
        EntityId entity,
        LedgerId ledgerId) =>
        entity.Value < SystemEntityIds.FirstEntityId
            ? ledger.CreateSystemAccountAsync(entity, ledgerId)
            : ledger.CreateAccountAsync(entity, ledgerId);

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not BuildEntityEffect build
            || !context.CreatedEntities.Remove(effect, out var entityId)
            || context.World == null)
            return;

        var built = new EntityId((ulong)entityId);
        var source = build.ComponentsFrom ?? build.Builder;
        if (context.Ledger != null)
        {
            var batch = build.Components
                .Where(pair => pair.Value > UInt128.Zero)
                .OrderBy(pair => pair.Key)
                .Select(pair => (
                    AccountId.From(built, new LedgerId(pair.Key)),
                    AccountId.From(source, new LedgerId(pair.Key)),
                    new QuantumMass(pair.Value),
                    context.Ledger.NextTransferId()))
                .ToList();
            await context.Ledger.TransferBatchLinkedAsync(batch, linked: true);
        }

        await context.World.DeleteEntityAsync(entityId, ct);
    }
}
