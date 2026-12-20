using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Задаёт курс кораблю через NavigationRepository; при откате снимает только созданный курс.</summary>
public sealed class SetCourseEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(SetCourseEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not SetCourseEffect course)
            throw new ArgumentException("Ожидался SetCourseEffect.", nameof(effect));
        var navigation = context.Navigation
            ?? throw new InvalidOperationException("Репозиторий навигации не подключён.");
        var entityId = checked((long)course.Entity.Value);
        var status = await navigation.GetStatusAsync(entityId, ct)
            ?? throw new InvalidOperationException($"Сущность {entityId} не найдена.");

        // Любой активный курс (target или heading) не перезаписываем.
        if (status.TargetX.HasValue)
            return;

        if (status.X == course.TargetX && status.Y == course.TargetY)
            return;

        try
        {
            await navigation.SetCourseAsync(entityId, course.TargetX, course.TargetY, course.Speed, ct);
        }
        catch (InvalidOperationException)
        {
            // Гонка: курс уже появился между проверкой статуса и установкой — это no-op.
            return;
        }

        context.AppliedCourses.Add(entityId);
    }

    public async Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not SetCourseEffect course)
            return;
        var entityId = checked((long)course.Entity.Value);
        if (!context.AppliedCourses.Contains(entityId))
            return;

        var navigation = context.Navigation
            ?? throw new InvalidOperationException("Репозиторий навигации не подключён.");
        var status = await navigation.GetStatusAsync(entityId, ct);
        if (status.HasValue)
        {
            var (x, y, _, _, _) = status.Value;
            await navigation.UpdateShipStepAsync(
                entityId, x, y, arrived: true, nextRemainingHours: null, ct);
        }

        context.AppliedCourses.Remove(entityId);
    }
}
