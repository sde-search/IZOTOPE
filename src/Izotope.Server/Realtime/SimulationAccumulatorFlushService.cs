using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Realtime;

/// <summary>Периодический чекпоинт горячих остатков (FlushIntervalSeconds) и сброс при остановке.</summary>
public sealed class SimulationAccumulatorFlushService : BackgroundService
{
    private readonly SimulationAccumulatorStore _store;
    private readonly SimulationOptions _options;
    private readonly ILogger<SimulationAccumulatorFlushService> _logger;

    public SimulationAccumulatorFlushService(
        SimulationAccumulatorStore store,
        SimulationOptions options,
        ILogger<SimulationAccumulatorFlushService> logger)
    {
        _store = store;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.FlushIntervalSeconds));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await _store.FlushAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Simulation accumulator checkpoint failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // штатная остановка
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            await _store.FlushAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Simulation accumulator final flush failed.");
        }
    }
}
