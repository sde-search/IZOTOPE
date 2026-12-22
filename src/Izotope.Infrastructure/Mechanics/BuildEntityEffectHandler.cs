using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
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
        var anchor = await AnchorResolver.ResolveAsync(world, build, plan.Entity, ct);
        if (anchor != null)
            plan = plan with { Entity = WithState(plan.Entity, AnchorStateJson.WithAnchor(plan.Entity.State, anchor)) };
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
            context.AppliedTransferIds[effect] = batch.Select(entry => entry.Item4).ToList();
        }
        catch
        {
            await world.DeleteEntityAsync(entityId, ct);
            context.CreatedEntities.Remove(effect);
            context.AppliedTransferIds.Remove(effect);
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

    private static WorldEntityRecord WithState(WorldEntityRecord source, string state) => new()
    {
        Id = source.Id,
        TemplateName = source.TemplateName,
        DisplayName = source.DisplayName,
        X = source.X,
        Y = source.Y,
        SlotsJson = source.SlotsJson,
        ParentEntityId = source.ParentEntityId,
        BlueprintId = source.BlueprintId,
        Properties = source.Properties,
        State = state,
        ControllerPlayerId = source.ControllerPlayerId,
    };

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
            var active = build.Components
                .Where(pair => pair.Value > UInt128.Zero)
                .OrderBy(pair => pair.Key)
                .ToList();
            if (active.Count > 0
                && context.AppliedTransferIds.TryGetValue(effect, out var forwardIds)
                && forwardIds.Count == active.Count)
            {
                // Обратные переводы получают стабильные id от прямых, чтобы откат был идемпотентен.
                var batch = active
                    .Select((pair, index) => (
                        AccountId.From(built, new LedgerId(pair.Key)),
                        AccountId.From(source, new LedgerId(pair.Key)),
                        new QuantumMass(pair.Value),
                        DeterministicTransferId.FromKey($"rollback:{forwardIds[index]}", (uint)index)))
                    .ToList();
                await context.Ledger.TransferBatchLinkedAsync(batch, linked: true);
            }

            context.AppliedTransferIds.Remove(effect);
        }

        await context.World.DeleteEntityAsync(entityId, ct);
    }
}
