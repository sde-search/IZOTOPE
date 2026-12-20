using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

public sealed record TickMetricsSnapshot
{
    [JsonPropertyName("lastTickMs")]
    public long LastTickMs { get; init; }

    [JsonPropertyName("p95TickMs")]
    public double P95TickMs { get; init; }

    [JsonPropertyName("activeEntities")]
    public int ActiveEntities { get; init; }

    [JsonPropertyName("lastDbWrites")]
    public long LastDbWrites { get; init; }

    [JsonPropertyName("phaseMs")]
    public IReadOnlyDictionary<string, long> PhaseMs { get; init; } = new Dictionary<string, long>();
}

/// <summary>Кольцевой буфер метрик тиков (60 замеров) для /api/turns/clock.</summary>
public sealed class TickMetrics
{
    private const int Capacity = 60;
    private readonly object _sync = new();
    private readonly Queue<long> _ticks = new();
    private TickMetricsSnapshot _last = new();

    public void Record(
        long tickMs,
        IReadOnlyDictionary<int, long> phaseMs,
        int activeEntities,
        long dbWrites)
    {
        lock (_sync)
        {
            _ticks.Enqueue(tickMs);
            while (_ticks.Count > Capacity)
                _ticks.Dequeue();
            _last = new TickMetricsSnapshot
            {
                LastTickMs = tickMs,
                P95TickMs = P95(),
                ActiveEntities = activeEntities,
                LastDbWrites = dbWrites,
                PhaseMs = phaseMs.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
            };
        }
    }

    public TickMetricsSnapshot Snapshot()
    {
        lock (_sync)
            return _last with { P95TickMs = P95() };
    }

    private double P95()
    {
        if (_ticks.Count == 0)
            return 0;
        var sorted = _ticks.OrderBy(value => value).ToList();
        var index = Math.Clamp((int)Math.Ceiling(sorted.Count * 0.95) - 1, 0, sorted.Count - 1);
        return sorted[index];
    }
}
