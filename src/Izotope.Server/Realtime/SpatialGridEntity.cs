namespace Izotope.Server.Realtime;

/// <summary>Запись пространственной сетки (координаты остаются на сервере).</summary>
public readonly record struct SpatialGridEntity(long Id, string TemplateName, long X, long Y);
