using System.Text.Json.Serialization;

namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Тело запроса POST /api/navigation/course.
/// </summary>
public sealed class CourseRequest
{
    [JsonPropertyName("targetX")]
    public long TargetX { get; init; }

    [JsonPropertyName("targetY")]
    public long TargetY { get; init; }
}