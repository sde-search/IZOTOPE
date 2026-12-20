namespace Izotope.Server.Features.Glyphs;

/// <summary>
/// Запрос на прокладку курса по азимуту (0..359°) на заданное число часов.
/// </summary>
public sealed class HeadingCourseRequest
{
    public int HeadingDeg { get; init; }
    public long Hours { get; init; } = 24;
    public string? EntityId { get; init; }
}
