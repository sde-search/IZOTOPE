using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Потокобезопасный обработчик ходов.
/// Сериализует фоновый таймер и ручные DEV-тики через SemaphoreSlim,
/// исключая конфликты и гонки в PostgreSQL.
/// </summary>
public sealed class TurnProcessor
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly NavigationRepository? _navRepo;
    private readonly TurnStateRepository? _turnRepo;
    private readonly TurnOptions _options;
    private readonly ILogger<TurnProcessor> _logger;
    private long _nextAutoTickUnixMs;

    public TurnProcessor(
        TurnOptions options,
        ILogger<TurnProcessor> logger,
        NavigationRepository? navRepo = null,
        TurnStateRepository? turnRepo = null)
    {
        _options = options;
        _logger = logger;
        _navRepo = navRepo;
        _turnRepo = turnRepo;
    }

    public void SetNextAutoTickUtc(DateTimeOffset nextUtc)
    {
        Interlocked.Exchange(ref _nextAutoTickUnixMs, nextUtc.ToUnixTimeMilliseconds());
    }

    public async Task<TickResultDto> ProcessTicksAsync(int count, string source, CancellationToken ct = default)
    {
        if (_navRepo == null || _turnRepo == null)
            return new TickResultDto();

        var safeCount = Math.Clamp(count, 1, 24);

        await _lock.WaitAsync(ct);
        try
        {
            long totalShipsMoved = 0;
            long totalShipsArrived = 0;

            for (var t = 0; t < safeCount; t++)
            {
                await _turnRepo.IncrementTurnAsync(ct);
                var activeCourses = await _navRepo.GetActiveCoursesAsync(ct);

                foreach (var (shipId, x, y, targetX, targetY, speed) in activeCourses)
                {
                    var step = NavigationMath.CalculateStep(x, y, targetX, targetY, speed);
                    totalShipsMoved++;
                    await _navRepo.UpdateShipPositionAsync(shipId, step.NewX, step.NewY, step.Arrived, ct);
                    if (step.Arrived)
                        totalShipsArrived++;
                }
            }

            var newTurn = await _turnRepo.GetCurrentTurnAsync(ct);
            _logger.LogInformation(
                "Turn tick ({Source}): +{Ticks}h -> turn #{Turn}, moved={Moved}, arrived={Arrived}",
                source, safeCount, newTurn, totalShipsMoved, totalShipsArrived);

            return new TickResultDto
            {
                CurrentTurn = newTurn,
                TicksProcessed = safeCount,
                ShipsMoved = totalShipsMoved,
                ShipsArrived = totalShipsArrived,
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<TurnClockDto> GetClockStatusAsync(CancellationToken ct = default)
    {
        var currentTurn = _turnRepo != null ? await _turnRepo.GetCurrentTurnAsync(ct) : 0;
        var nextMs = Interlocked.Read(ref _nextAutoTickUnixMs);
        string? nextIso = null;
        long secondsLeft = 0;

        if (_options.AutoTickEnabled && nextMs > 0)
        {
            var nextUtc = DateTimeOffset.FromUnixTimeMilliseconds(nextMs);
            nextIso = nextUtc.ToString("O");
            var diff = (long)Math.Ceiling((nextUtc - DateTimeOffset.UtcNow).TotalSeconds);
            secondsLeft = Math.Max(0, diff);
        }

        return new TurnClockDto
        {
            CurrentTurn = currentTurn,
            AutoTickEnabled = _options.AutoTickEnabled,
            IntervalSeconds = _options.TickIntervalSeconds,
            NextTickUtc = nextIso,
            SecondsUntilNextTick = secondsLeft,
            AllowManualTick = _options.AllowManualTick,
        };
    }
}
