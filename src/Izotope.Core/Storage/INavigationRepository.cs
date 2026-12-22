namespace Izotope.Core.Storage;

/// <summary>
/// Хранилище навигации кораблей.
/// </summary>
public interface INavigationRepository
{
    Task SetCourseAsync(long shipEntityId, long targetX, long targetY, long speed, CancellationToken ct = default);
    /// <summary>Курс на сущность (движущуюся цель); по умолчанию делегирует точке.</summary>
    Task SetCourseAsync(
        long shipEntityId,
        long targetX,
        long targetY,
        long speed,
        long? targetEntityId,
        CancellationToken ct = default) =>
        SetCourseAsync(shipEntityId, targetX, targetY, speed, ct);
    Task SetHeadingCourseAsync(long shipEntityId, int headingDeg, long hours, long speed, CancellationToken ct = default);
    Task<(long X, long Y, long? TargetX, long? TargetY, long? Speed)> GetStatusAsync(long shipEntityId, CancellationToken ct = default);
    Task<FullNavigationStatus?> GetFullStatusAsync(long shipEntityId, CancellationToken ct = default);
    Task UpdateShipPositionAsync(long shipEntityId, long newX, long newY, bool arrived, CancellationToken ct = default);
    Task UpdateShipStepAsync(long shipId, long newX, long newY, bool arrived, long? nextRemainingHours, CancellationToken ct = default);
    Task ClearAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ActiveCourse>> GetActiveCourseDetailsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<(long EntityId, long X, long Y)>> GetMovingEntitiesAsync(CancellationToken ct = default);
}

public sealed class FullNavigationStatus
{
    public long X { get; init; }
    public long Y { get; init; }
    public long? TargetX { get; init; }
    public long? TargetY { get; init; }
    public long Speed { get; init; }
    public string Mode { get; init; } = "idle";
    public int? HeadingDeg { get; init; }
    public long? RemainingHours { get; init; }
}

public sealed class ActiveCourse
{
    public long ShipId { get; init; }
    public long X { get; init; }
    public long Y { get; init; }
    public long TargetX { get; init; }
    public long TargetY { get; init; }
    public long Speed { get; init; }
    public string Mode { get; init; } = "target";
    public int? HeadingDeg { get; init; }
    public long? RemainingHours { get; init; }
}