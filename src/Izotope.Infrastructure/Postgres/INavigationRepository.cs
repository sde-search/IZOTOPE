namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Минимальный контракт навигации для обработчиков эффектов механик
/// (чтение статуса, установка курса и шаг/остановка корабля).
/// </summary>
public interface INavigationRepository
{
    Task<(long X, long Y, long? TargetX, long? TargetY, long? Speed)?> GetStatusAsync(
        long shipEntityId, CancellationToken ct = default);

    /// <summary>Задаёт курс; если курс уже есть — выбрасывает InvalidOperationException.</summary>
    Task SetCourseAsync(
        long shipEntityId, long targetX, long targetY, long speed, CancellationToken ct = default);

    Task UpdateShipStepAsync(
        long shipEntityId, long newX, long newY, bool arrived, long? nextRemainingHours,
        CancellationToken ct = default);
}
