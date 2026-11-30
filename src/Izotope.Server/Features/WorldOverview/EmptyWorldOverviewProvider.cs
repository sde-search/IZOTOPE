namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Временная заглушка провайдера WorldOverview.
/// Возвращает IsWorldGenerated = false и пустые списки.
/// Будет заменена на реальную реализацию после подключения генератора мира.
/// </summary>
public sealed class EmptyWorldOverviewProvider : IWorldOverviewProvider
{
    public Task<WorldOverviewResponse> GetOverviewAsync()
    {
        return Task.FromResult(new WorldOverviewResponse());
    }
}