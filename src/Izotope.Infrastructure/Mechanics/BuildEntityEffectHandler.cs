using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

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
        var ledger = context.Ledger ?? throw new InvalidOperationException("TigerBeetle не подключён.");

        var entityId = await world.AllocateEntityIdAsync(ct);
        var plan = BuildEntityPlanner.Create(build, entityId);
        var built = new EntityId((ulong)entityId);
        var builder = build.Builder;

        await world.BulkInsertAsync([plan.Entity], ct);
        context.CreatedEntities[effect] = entityId;

        try
        {
            foreach (var transfer in plan.Transfers)
            {
                await ledger.CreateAccountAsync(built, transfer.Ledger);
                await ledger.CreateAccountAsync(builder, transfer.Ledger);
            }

            var batch = plan.Transfers
                .Select(transfer => (
                    AccountId.From(builder, transfer.Ledger),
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

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not BuildEntityEffect build
            || !context.CreatedEntities.Remove(effect, out var entityId)
            || context.World == null)
            return;

        var built = new EntityId((ulong)entityId);
        if (context.Ledger != null)
        {
            var batch = build.Components
                .Where(pair => pair.Value > UInt128.Zero)
                .OrderBy(pair => pair.Key)
                .Select(pair => (
                    AccountId.From(built, new LedgerId(pair.Key)),
                    AccountId.From(build.Builder, new LedgerId(pair.Key)),
                    new QuantumMass(pair.Value),
                    context.Ledger.NextTransferId()))
                .ToList();
            await context.Ledger.TransferBatchLinkedAsync(batch, linked: true);
        }

        await context.World.DeleteEntityAsync(entityId, ct);
    }
}
