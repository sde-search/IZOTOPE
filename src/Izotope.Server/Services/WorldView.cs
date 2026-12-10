using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>Реализация IWorldView поверх world_entities.</summary>
public sealed class WorldView : IWorldView
{
    private readonly WorldRepository _world;

    public WorldView(WorldRepository world)
    {
        _world = world;
    }

    public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
        _world.GetEntityWithSlotsAsync(entityId, ct);

    public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
        long x, long y, long radius, int limit, CancellationToken ct = default) =>
        _world.FindNearbyAsync(x, y, radius, limit, ct);
}
