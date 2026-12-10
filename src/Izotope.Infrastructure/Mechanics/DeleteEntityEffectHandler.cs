using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Удаляет сущность из мира.</summary>
public sealed class DeleteEntityEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(DeleteEntityEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not DeleteEntityEffect delete)
            throw new ArgumentException("Ожидался DeleteEntityEffect.", nameof(effect));
        var world = context.World ?? throw new InvalidOperationException("PostgreSQL не подключён.");
        await world.DeleteEntityAsync(checked((long)delete.Entity.Value), ct);
    }
}
