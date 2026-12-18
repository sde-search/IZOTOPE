using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Сохраняет состояние механики в world_entities.state.</summary>
public sealed class SetStateEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(SetStateEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not SetStateEffect state)
            throw new ArgumentException("Ожидался SetStateEffect.", nameof(effect));
        var world = context.World ?? throw new InvalidOperationException("PostgreSQL не подключён.");
        var entityId = checked((long)state.Entity.Value);
        var key = (entityId, state.MechanicKey);

        // Первое применение важнее: сохраняем состояние, которое было до всей цепочки.
        if (!context.PreviousMechanicState.ContainsKey(key))
        {
            var previous = await world.GetMechanicStateAsync(entityId, state.MechanicKey, ct);
            context.PreviousMechanicState[key] = previous;
        }

        await world.UpdateMechanicStateAsync(entityId, state.MechanicKey, state.Json, ct);
    }

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not SetStateEffect state)
            return;
        var world = context.World ?? throw new InvalidOperationException("PostgreSQL не подключён.");
        var entityId = checked((long)state.Entity.Value);
        var key = (entityId, state.MechanicKey);
        if (!context.PreviousMechanicState.TryGetValue(key, out var previous))
            throw new InvalidOperationException(
                $"Нет прежнего состояния для отката SetStateEffect ({state.MechanicKey}, сущность {entityId}).");

        await world.UpdateMechanicStateAsync(entityId, state.MechanicKey, previous, ct);
    }
}
