using System.Collections.Concurrent;

namespace Izotope.Server.Realtime;

/// <summary>Active Set: сущности, у которых есть незавершённая работа в текущем real-time цикле.</summary>
public sealed class ActiveEntityTracker
{
    private readonly ConcurrentDictionary<long, ActiveFlags> _active = new();

    public void Set(long entityId, ActiveFlags flags)
    {
        if (flags == ActiveFlags.None)
        {
            _active.TryRemove(entityId, out _);
            return;
        }

        _active[entityId] = flags;
    }

    public void Add(long entityId, ActiveFlags flag)
    {
        if (flag == ActiveFlags.None)
            return;
        _active.AddOrUpdate(entityId, flag, (_, current) => current | flag);
    }

    public void Remove(long entityId, ActiveFlags flag)
    {
        if (flag == ActiveFlags.None)
            return;
        while (true)
        {
            if (!_active.TryGetValue(entityId, out var current))
                return;
            var next = current & ~flag;
            if (next == ActiveFlags.None)
            {
                if (_active.TryRemove(new KeyValuePair<long, ActiveFlags>(entityId, current)))
                    return;
            }
            else if (_active.TryUpdate(entityId, next, current))
            {
                return;
            }
        }
    }

    public bool IsActive(long entityId) => _active.ContainsKey(entityId);

    public bool Has(long entityId, ActiveFlags flag) =>
        _active.TryGetValue(entityId, out var flags) && (flags & flag) == flag;

    public IReadOnlyList<(long EntityId, ActiveFlags Flags)> Snapshot() =>
        _active.Select(pair => (pair.Key, pair.Value)).ToList();

    public int Count => _active.Count;

    public void Clear() => _active.Clear();
}
