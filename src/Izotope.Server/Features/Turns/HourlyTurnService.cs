using Izotope.Infrastructure.Postgres;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фоновый серверный таймер ходов (по умолчанию 1 тик = 1 реальный час).
/// Восстанавливает расписание из PostgreSQL (world_state.next_tick_utc) после рестарта
/// и не обрывает уже начатый тик при штатной остановке (SIGTERM).
/// </summary>
public sealed class HourlyTurnService : BackgroundService
{
    private readonly TurnProcessor _processor;
    private readonly TurnOptions _options;
    private readonly ILogger<HourlyTurnService> _logger;
    private readonly TurnStateRepository? _turnRepo;

    public HourlyTurnService(
        TurnProcessor processor,
        TurnOptions options,
        ILogger<HourlyTurnService> logger,
        TurnStateRepository? turnRepo = null)
    {
        _processor = processor;
        _options = options;
        _logger = logger;
        _turnRepo = turnRepo;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.AutoTickEnabled)
        {
            _logger.LogInformation("Auto turn timer is disabled by configuration.");
            return;
        }

        var intervalSec = Math.Max(1, _options.TickIntervalSeconds);
        var interval = TimeSpan.FromSeconds(intervalSec);
        var nextTickUtc = await ResolveInitialNextTickAsync(interval, stoppingToken);

        _processor.SetNextAutoTickUtc(nextTickUtc);
        _logger.LogInformation(
            "Auto turn timer started: mode={Mode}, interval={IntervalSeconds}s, dt={Dt}s, nextTickUtc={NextTickUtc:O}",
            _options.SimulationMode, intervalSec, _options.DtSeconds, nextTickUtc);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = nextTickUtc - DateTimeOffset.UtcNow;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, stoppingToken);

                if (stoppingToken.IsCancellationRequested)
                    break;

                var scheduled = nextTickUtc;
                var now = DateTimeOffset.UtcNow;
                nextTickUtc = now.Add(interval);
                _processor.SetNextAutoTickUtc(nextTickUtc);
                await SaveNextTickSafeAsync(nextTickUtc);
                var lateSeconds = Math.Max(0, (long)Math.Floor((now - scheduled).TotalSeconds));
                var dt = Math.Clamp(
                    _options.DtSeconds + lateSeconds,
                    1L,
                    Math.Max(1, _options.MaxCatchupDtSeconds));

                try
                {
                    // Передаём CancellationToken.None, чтобы SIGTERM не оборвал уже начатый тик на середине
                    await _processor.ProcessTicksAsync(
                        1, "auto-timer", CancellationToken.None, dtSeconds: dt);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Auto turn tick failed; timer will retry on next interval.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Штатная остановка сервера между тиками
        }
    }

    private async Task<DateTimeOffset> ResolveInitialNextTickAsync(TimeSpan interval, CancellationToken ct)
    {
        DateTimeOffset? saved = null;
        if (_turnRepo != null)
        {
            try
            {
                saved = await _turnRepo.GetNextTickUtcAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read next_tick_utc from database; using fresh interval.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var resolved = TurnSchedule.ResolveInitial(saved, now, interval);
        if (resolved.ResetStaleFuture)
        {
            _logger.LogWarning(
                "Stored next_tick_utc={Saved:O} is beyond interval {IntervalSeconds}s; resetting to {Next:O}.",
                saved, interval.TotalSeconds, resolved.NextUtc);
        }

        if (!saved.HasValue || resolved.NextUtc != saved.Value)
            await SaveNextTickSafeAsync(resolved.NextUtc);
        return resolved.NextUtc;
    }

    private async Task SaveNextTickSafeAsync(DateTimeOffset nextTickUtc)
    {
        if (_turnRepo == null) return;
        try
        {
            await _turnRepo.SetNextTickUtcAsync(nextTickUtc, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist next_tick_utc={NextTickUtc:O}", nextTickUtc);
        }
    }
}
