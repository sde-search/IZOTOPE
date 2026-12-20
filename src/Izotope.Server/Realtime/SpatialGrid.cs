using System.Collections.Concurrent;

namespace Izotope.Server.Realtime;

/// <summary>In-memory двумерная хеш-сетка сущностей для волн и радара.</summary>
public sealed class SpatialGrid
{
    public const long DefaultCellSize = 10_000;
    private readonly long _cellSize;
    private readonly ConcurrentDictionary<(long CellX, long CellY), ConcurrentDictionary<long, SpatialGridEntity>> _cells = new();
    private readonly ConcurrentDictionary<long, SpatialGridEntity> _entities = new();

    public SpatialGrid(long cellSize = DefaultCellSize)
    {
        _cellSize = Math.Max(1, cellSize);
    }

    public int Count => _entities.Count;

    public void Upsert(long entityId, long x, long y, string kind = "Entity")
    {
        var updated = new SpatialGridEntity(entityId, kind ?? "", x, y);
        if (_entities.TryGetValue(entityId, out var previous))
        {
            var oldCell = CellOf(previous.X, previous.Y);
            var newCell = CellOf(x, y);
            if (oldCell != newCell && _cells.TryGetValue(oldCell, out var oldBucket))
                oldBucket.TryRemove(entityId, out _);
        }

        _entities[entityId] = updated;
        var cell = CellOf(x, y);
        _cells.GetOrAdd(cell, _ => new ConcurrentDictionary<long, SpatialGridEntity>())[entityId] = updated;
    }

    public void Remove(long entityId)
    {
        if (!_entities.TryRemove(entityId, out var previous))
            return;
        var cell = CellOf(previous.X, previous.Y);
        if (_cells.TryGetValue(cell, out var bucket))
            bucket.TryRemove(entityId, out _);
    }

    public void Clear()
    {
        _entities.Clear();
        _cells.Clear();
    }

    public IReadOnlyList<SpatialGridEntity> QueryBox(long minX, long maxX, long minY, long maxY)
    {
        var minCell = CellOf(minX, minY);
        var maxCell = CellOf(maxX, maxY);
        var result = new List<SpatialGridEntity>();
        for (var cx = minCell.CellX; cx <= maxCell.CellX; cx++)
        {
            for (var cy = minCell.CellY; cy <= maxCell.CellY; cy++)
            {
                if (!_cells.TryGetValue((cx, cy), out var bucket))
                    continue;
                foreach (var entity in bucket.Values)
                {
                    if (entity.X >= minX && entity.X <= maxX
                        && entity.Y >= minY && entity.Y <= maxY)
                        result.Add(entity);
                }
            }
        }

        return result;
    }

    private (long CellX, long CellY) CellOf(long x, long y) =>
        (FloorDiv(x, _cellSize), FloorDiv(y, _cellSize));

    private static long FloorDiv(long value, long divisor)
    {
        var quotient = value / divisor;
        var remainder = value % divisor;
        if (remainder < 0)
            quotient--;
        return quotient;
    }
}
