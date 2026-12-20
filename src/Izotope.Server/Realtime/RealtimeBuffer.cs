namespace Izotope.Server.Realtime;

/// <summary>Потокобезопасный буфер событий текущего запроса/тика.</summary>
public sealed class RealtimeBuffer : IRealtimeBuffer
{
    private readonly object _sync = new();
    private readonly List<PendingRealtimeEvent> _events = [];
    private string? _causationId;

    public void SetCausationId(string? causationId)
    {
        var normalized = string.IsNullOrWhiteSpace(causationId) ? null : causationId.Trim();
        lock (_sync)
            _causationId = normalized;
    }

    public void Enqueue(string stream, long turn, string type, object payload)
    {
        if (string.IsNullOrWhiteSpace(stream) || string.IsNullOrWhiteSpace(type))
            return;

        lock (_sync)
            _events.Add(new PendingRealtimeEvent(stream, turn, type, payload, _causationId));
    }

    public IReadOnlyList<PendingRealtimeEvent> Drain()
    {
        lock (_sync)
        {
            if (_events.Count == 0)
                return [];
            var drained = _events.ToList();
            _events.Clear();
            return drained;
        }
    }

    public void Clear()
    {
        lock (_sync)
            _events.Clear();
    }
}
