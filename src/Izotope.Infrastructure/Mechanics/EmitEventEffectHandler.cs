using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Пишет событие механики в world_events.</summary>
public sealed class EmitEventEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(EmitEventEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not EmitEventEffect emit)
            throw new ArgumentException("Ожидался EmitEventEffect.", nameof(effect));
        var events = context.Events ?? throw new InvalidOperationException("Журнал событий не подключён.");
        await events.AppendAsync(context.Turn, emit.Kind, emit.Message, emit.Entity is { } e ? checked((long)e.Value) : (long?)null, ct);
    }
}
