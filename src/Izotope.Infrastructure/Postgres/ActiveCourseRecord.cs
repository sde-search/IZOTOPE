namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Активный курс корабля: либо полёт к точке (Mode = "target"),
/// либо полёт по азимуту 0..359° (Mode = "heading").
/// </summary>
public sealed class ActiveCourseRecord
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
    public long? RemainingSeconds { get; init; }
    /// <summary>Движущаяся цель курса (планета); null — статичная точка.</summary>
    public long? TargetEntityId { get; init; }
}
