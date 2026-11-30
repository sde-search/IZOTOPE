namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Провайдер данных для эндпоинта WorldOverview.
/// Реализация подменяется через DI: заглушка на этапе v0.1,
/// реальная реализация — после подключения генератора мира.
/// </summary>
public interface IWorldOverviewProvider
{
    /// <summary>
    /// Возвращает сводку по текущему состоянию мира.
    /// </summary>
    Task<WorldOverviewResponse> GetOverviewAsync();
}