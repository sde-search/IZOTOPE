using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Преобразует вещество на счетах сущности 1:1; откат — обратное преобразование.</summary>
public sealed class ConvertSubstanceEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(ConvertSubstanceEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not ConvertSubstanceEffect convert)
            throw new ArgumentException("Ожидался ConvertSubstanceEffect.", nameof(effect));
        if (convert.Amount == UInt128.Zero)
            return;
        var ledger = context.Ledger ?? throw new InvalidOperationException("Леджер не подключён.");

        await ledger.ConvertSubstanceAsync(
            convert.Entity,
            convert.From,
            convert.Entity,
            convert.To,
            new QuantumMass(convert.Amount),
            convert.IdempotencyKey);
    }

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not ConvertSubstanceEffect convert || convert.Amount == UInt128.Zero || context.Ledger == null)
            return;

        await context.Ledger.ConvertSubstanceAsync(
            convert.Entity,
            convert.To,
            convert.Entity,
            convert.From,
            new QuantumMass(convert.Amount),
            (convert.IdempotencyKey ?? "") + ":rollback");
    }
}
