using Izotope.Infrastructure.Postgres;
using Microsoft.Extensions.Hosting;

namespace Izotope.Server.Realtime;

/// <summary>Прогрев SpatialGrid из мира при старте сервера.</summary>
public sealed class SpatialGridWarmupService : IHostedService
{
    private readonly SpatialGrid _grid;
    private readonly WorldRepository? _world;

    public SpatialGridWarmupService(SpatialGrid grid, WorldRepository? world = null)
    {
        _grid = grid;
        _world = world;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_world == null)
            return;
        try
        {
            foreach (var entity in await _world.GetAllEntitiesAsync(cancellationToken))
                _grid.Upsert(entity.Id, entity.X, entity.Y, entity.TemplateName);
        }
        catch
        {
            // Прогрев не должен мешать старту сервера.
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
