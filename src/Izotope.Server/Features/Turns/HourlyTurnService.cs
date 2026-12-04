using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фоновый серверный таймер ходов (по умолчанию 1 тик = 1 реальный час).
/// Работает через TurnProcessor (SemaphoreSlim) и не конфликтует с ручными DEV-тиками.
/// </summary>
public sealed class HourlyTurnService : BackgroundService
{
    private readonly TurnProcessor _processor;
    private readonly TurnOptions _options;
    private readonly ILogger<HourlyTurnService> _logger;

    public HourlyTurnService(
        TurnProcessor processor,
        TurnOptions options,
        ILogger<HourlyTurnService> logger)
    {
        _processor = processor;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.AutoTickEnabled)
        {
            _logger.LogInformation("Auto turn timer is disabled by configuration.");
            return;
        }

        var intervalSec = Math.Max(10, _options.TickIntervalSeconds);
        var interval = TimeSpan.FromSeconds(intervalSec);
        _logger.LogInformation("Auto turn timer started: interval={IntervalSeconds}s", intervalSec);

        using var timer = new PeriodicTimer(interval);
        _processor.SetNextAutoTickUtc(DateTimeOffset.UtcNow.Add(interval));

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                _processor.SetNextAutoTickUtc(DateTimeOffset.UtcNow.Add(interval));
                try
                {
                    await _processor.ProcessTicksAsync(1, "auto-timer", stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Auto turn tick failed; timer will retry on next interval.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Штатная остановка сервера
        }
    }
}
