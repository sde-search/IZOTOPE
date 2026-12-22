using Izotope.Server.Realtime;

namespace Izotope.Server.Tests;

public class TickMetricsTests
{
    [Fact]
    public void Metrics_keeps_last_phase_times_and_computes_p95()
    {
        var metrics = new TickMetrics();
        for (var i = 1; i <= 100; i++)
            metrics.Record(i, new Dictionary<int, long> { [100] = i, [200] = i * 2 }, 5, i);

        var snapshot = metrics.Snapshot();
        Assert.Equal(100, snapshot.LastTickMs);
        Assert.Equal(97, snapshot.P95TickMs);
        Assert.Equal(5, snapshot.ActiveEntities);
        Assert.Equal(100, snapshot.LastDbWrites);
        Assert.Equal(100, snapshot.PhaseMs["100"]);
        Assert.Equal(200, snapshot.PhaseMs["200"]);
    }
}
