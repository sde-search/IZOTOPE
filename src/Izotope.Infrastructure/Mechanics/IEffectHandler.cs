using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Обработчик одного типа эффекта. Новый тип = новый обработчик.</summary>
public interface IEffectHandler
{
    Type EffectType { get; }
    Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct);
    Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct) => Task.CompletedTask;
}
