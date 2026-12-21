namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Сущность внутри квадрата радара. Координаты не покидают сервер.
/// </summary>
public readonly record struct RadarCandidate(long Id, string TemplateName, long X, long Y, string? DisplayName = null);
