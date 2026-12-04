using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Потокобезопасный обработчик ходов.
/// Сериализует фоновый таймер и ручные DEV-тики через SemaphoreSlim,
/// поддерживает движение к точке ('target') и по азимуту ('heading'),
/// фиксирует прибытие в explored_sectors и player_events.
/// </summary>
public sealed class TurnProcessor
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly NavigationRepository? _navRepo;
    private readonly TurnStateRepository? _turnRepo;
    private readonly ExploredSectorRepository? _exploredRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly GlyphCodec? _codec;
    private readonly SignalWaveTickHandler? _waveHandler;
    private readonly FuelTurnHandler? _fuelHandler;
    private readonly TurnOptions _options;
    private readonly ILogger<TurnProcessor> _logger;
    private long _nextAutoTickUnixMs;

    public TurnProcessor(
        TurnOptions options,
        ILogger<TurnProcessor> logger,
        NavigationRepository? navRepo = null,
        TurnStateRepository? turnRepo = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null,
        SignalWaveTickHandler? waveHandler = null,
        FuelTurnHandler? fuelHandler = null)
    {
        _options = options;
        _logger = logger;
        _navRepo = navRepo;
        _turnRepo = turnRepo;
        _exploredRepo = exploredRepo;
        _eventsRepo = eventsRepo;
        _codec = codec;
        _waveHandler = waveHandler;
        _fuelHandler = fuelHandler;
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
                var currentTurn = await _turnRepo.GetCurrentTurnAsync(ct);
                var activeCourses = await _navRepo.GetActiveCourseDetailsAsync(ct);
                var movedThisTick = new HashSet<long>();

                foreach (var c in activeCourses)
                {
                    // Проверяем и списываем топливо за час полёта
                    if (_fuelHandler != null && !await _fuelHandler.TryBurnForFlightAsync(c.ShipId, currentTurn, ct))
                    {
                        await _navRepo.UpdateShipStepAsync(c.ShipId, c.X, c.Y, arrived: true, nextRemainingHours: null, ct);
                        continue;
                    }

                    movedThisTick.Add(c.ShipId);

                    NavigationStepResult step;
                    long? nextRemaining = null;

                    if (c.Mode == "heading" && c.HeadingDeg.HasValue)
                    {
                        var rem = c.RemainingHours ?? 1;
                        step = NavigationMath.CalculateHeadingStep(c.X, c.Y, c.HeadingDeg.Value, c.Speed, rem);
                        nextRemaining = step.Arrived ? null : Math.Max(0, rem - 1);
                    }
                    else
                    {
                        step = NavigationMath.CalculateStep(c.X, c.Y, c.TargetX, c.TargetY, c.Speed);
                    }

                    totalShipsMoved++;
                    await _navRepo.UpdateShipStepAsync(c.ShipId, step.NewX, step.NewY, step.Arrived, nextRemaining, ct);

                    if (step.Arrived)
                    {
                        totalShipsArrived++;
                        if (_exploredRepo != null)
                            await _exploredRepo.MarkExploredAsync(step.NewX, step.NewY, null, currentTurn, ct);

                        if (_eventsRepo != null && _codec != null)
                        {
                            var glyph = _codec.EncodeStable(step.NewX, step.NewY);
                            var msg = c.Mode == "heading"
                                ? $"Полёт по азимуту {c.HeadingDeg}° завершён. Текущий сектор: {glyph}"
                                : $"Прибытие в сектор {glyph}. Корабль перешёл в дрейф.";
                            await _eventsRepo.AppendByShipAsync(c.ShipId, currentTurn, "arrival", msg, ct);
                        }
                    }
                }

                // Сбор топлива от ближайшей звезды для кораблей на стоянке
                if (_fuelHandler != null)
                    await _fuelHandler.ProcessIdleHarvestAsync(movedThisTick, ct);

                // Распространение волн сканера/чата и доставка отражённого эха
                if (_waveHandler != null)
                    await _waveHandler.ProcessTickAsync(currentTurn, ct);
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
