using System.Diagnostics;
using System.Runtime.ExceptionServices;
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
        catch (Exception original)
        {
            var rollbackErrors = new List<string>();
            for (var i = applied.Count - 1; i >= 0; i--)
            {
                var effect = applied[i];
                try
                {
                    // Откат идёт даже при отмене токена: иначе применённое останется в мире.
                    await _handlers[effect.GetType()].RollbackAsync(effect, context, CancellationToken.None);
                }
                catch (Exception rollbackError)
                {
                    // Ошибка отката не маскирует исходное исключение и не останавливает остальные откаты.
                    var message = $"{effect.GetType().Name}: {rollbackError.GetType().Name}: {rollbackError.Message}";
                    rollbackErrors.Add(message);
                    Trace.TraceError($"Откат эффекта {message}");
                }
            }

            if (rollbackErrors.Count > 0)
                original.Data["rollback"] = rollbackErrors;

            ExceptionDispatchInfo.Capture(original).Throw();
            throw;
        }
    }
}
