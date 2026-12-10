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
        await world.UpdateMechanicStateAsync(checked((long)state.Entity.Value), state.MechanicKey, state.Json, ct);
    }
}
