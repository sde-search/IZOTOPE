using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Применяет эффекты по порядку; при ошибке откатывает уже применённые.</summary>
public sealed class EffectExecutor
{
    private readonly IReadOnlyDictionary<Type, IEffectHandler> _handlers;

    public EffectExecutor(IEnumerable<IEffectHandler> handlers)
    {
        _handlers = handlers.ToDictionary(handler => handler.EffectType);
    }

    public async Task ExecuteAsync(
        IReadOnlyList<MechanicEffect> effects,
        EffectContext context,
        CancellationToken ct = default)
    {
        foreach (var effect in effects)
        {
            if (!_handlers.ContainsKey(effect.GetType()))
                throw new InvalidOperationException($"Нет обработчика эффекта {effect.GetType().Name}.");
        }

        var applied = new List<MechanicEffect>(effects.Count);
        try
        {
            foreach (var effect in effects)
            {
                await _handlers[effect.GetType()].ApplyAsync(effect, context, ct);
                applied.Add(effect);
            }
        }
        catch
        {
            for (var i = applied.Count - 1; i >= 0; i--)
                await _handlers[applied[i].GetType()].RollbackAsync(applied[i], context, ct);
            throw;
        }
    }
}
