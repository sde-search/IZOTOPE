using System.Diagnostics;
using Izotope.Core.Turns;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Потокобезопасный оркестратор часовых ходов.
/// Выполняет все зарегистрированные IServerTurnPhase по возрастанию Order внутри SemaphoreSlim.
/// </summary>
public sealed class TurnProcessor
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly TurnStateRepository? _turnRepo;
    private readonly TurnPhaseLogRepository? _phaseLog;
    private readonly IReadOnlyList<IServerTurnPhase> _phases;
    private readonly int[] _phaseOrders;
    private readonly TurnOptions _options;
    private readonly ILogger<TurnProcessor> _logger;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly IRealtimeDispatcher? _realtimeDispatcher;
    private readonly TickMetrics? _metrics;
    private readonly ActiveEntityTracker? _active;
    private long _nextAutoTickUnixMs;
    private long _lastClockDispatchUnixMs;

    public TurnProcessor(
        TurnOptions options,
        ILogger<TurnProcessor> logger,
        IEnumerable<IServerTurnPhase> phases,
        TurnStateRepository? turnRepo = null,
        TurnPhaseLogRepository? phaseLog = null,
        IServiceScopeFactory? scopeFactory = null,
        IRealtimeDispatcher? realtimeDispatcher = null,
        TickMetrics? metrics = null,
        ActiveEntityTracker? active = null)
    {
        _options = options;
        _logger = logger;
        _phases = phases.OrderBy(p => p.Order).ToList();
        _phaseOrders = _phases.Select(p => p.Order).ToArray();
        _turnRepo = turnRepo;
        _phaseLog = phaseLog;
        _scopeFactory = scopeFactory;
        _realtimeDispatcher = realtimeDispatcher;
        _metrics = metrics;
        _active = active;
    }

    public void SetNextAutoTickUtc(DateTimeOffset nextUtc)
    {
        Interlocked.Exchange(ref _nextAutoTickUnixMs, nextUtc.ToUnixTimeMilliseconds());
    }

    public async Task<TickResultDto> ProcessTicksAsync(
        int count,
        string source,
        CancellationToken ct = default,
        long? dtSeconds = null,
        bool forceClockTick = false)
    {
        if (_turnRepo == null)
            return new TickResultDto();

        var safeCount = Math.Clamp(count, 1, 24);

        await _lock.WaitAsync(ct);
        try
        {
            long totalShipsMoved = 0;
            long totalShipsArrived = 0;

            for (var t = 0; t < safeCount; t++)
            {
                var tickStarted = Stopwatch.StartNew();
                var tickDt = Math.Max(1, dtSeconds ?? _options.DtSeconds);
                var openTurn = await _turnRepo.GetCurrentTurnAsync(ct);
                var logged = _phaseLog != null
                    ? await _phaseLog.GetCompletedOrdersAsync(openTurn, ct)
                    : new HashSet<int>();

                long currentTurn;
                long simSeconds;
                IReadOnlySet<int> done;
                if (TurnPhaseGate.ShouldResumeOpenTurn(logged, _phaseOrders))
                {
                    currentTurn = openTurn;
                    simSeconds = await _turnRepo.GetSimSecondsAsync(ct);
                    done = logged;
                }
                else
                {
                    var advanced = await _turnRepo.AdvanceTurnAsync(tickDt, ct);
                    currentTurn = advanced.Turn;
                    simSeconds = advanced.SimSeconds;
                    done = new HashSet<int>();
                }

                using var scope = _scopeFactory?.CreateScope();
                var realtime = scope?.ServiceProvider.GetService<IRealtimeBuffer>()
                    ?? new RealtimeBuffer();
                var tickUtc = DateTimeOffset.UtcNow;
                var ctx = new TurnTickContext(currentTurn)
                {
                    Realtime = realtime,
                    DtSeconds = tickDt,
                    SimSeconds = simSeconds,
                    ServerUtc = tickUtc,
                };
                var phaseMs = new Dictionary<int, long>();
                try
                {
                    await TurnPhaseGate.RunPendingAsync(
                        _phases,
                        phase => phase.Order,
                        done,
                        async (phase, token) =>
                        {
                            var phaseWatch = Stopwatch.StartNew();
                            await phase.ExecuteAsync(ctx, token);
                            phaseWatch.Stop();
                            phaseMs[phase.Order] = phaseWatch.ElapsedMilliseconds;
                        },
                        async (order, token) =>
                        {
                            if (_phaseLog != null)
                                await _phaseLog.MarkCompletedAsync(currentTurn, order, token);
                        },
                        ct);
                }
                catch
                {
                    realtime.Clear();
                    throw;
                }

                tickStarted.Stop();
                var pending = realtime.Drain();
                if (_realtimeDispatcher != null)
                {
                    var nowUtc = DateTimeOffset.UtcNow;
                    var lastClockMs = Interlocked.Read(ref _lastClockDispatchUnixMs);
                    var clockDue = forceClockTick
                        || string.Equals(source, "manual-dev", StringComparison.Ordinal)
                        || lastClockMs == 0
                        || nowUtc.ToUnixTimeMilliseconds() - lastClockMs >= 5000;
                    if (pending.Count > 0 || clockDue)
                    {
                        try
                        {
                            var meta = BuildTickMeta(currentTurn, tickStarted.ElapsedMilliseconds, clockDue);
                            await _realtimeDispatcher.DispatchTickBundleAsync(meta, pending, ct);
                            if (clockDue)
                                Interlocked.Exchange(ref _lastClockDispatchUnixMs, nowUtc.ToUnixTimeMilliseconds());
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex,
                                "Realtime tick bundle dispatch failed for turn #{Turn}", currentTurn);
                        }
                    }
                }

                _metrics?.Record(
                    tickStarted.ElapsedMilliseconds,
                    phaseMs,
                    activeEntities: _active?.Count ?? 0,
                    dbWrites: pending.Count);
                if (tickStarted.ElapsedMilliseconds > 500)
                {
                    _logger.LogWarning(
                        "Slow tick #{Turn}: {Elapsed} ms", currentTurn, tickStarted.ElapsedMilliseconds);
                }

                totalShipsMoved += ctx.ShipsMoved;
                totalShipsArrived += ctx.ShipsArrived;
            }

            var newTurn = await _turnRepo.GetCurrentTurnAsync(ct);
            _logger.LogInformation(
                "Turn tick ({Source}): +{Ticks}h -> turn #{Turn}, phases={Phases}, moved={Moved}, arrived={Arrived}",
                source, safeCount, newTurn, _phases.Count, totalShipsMoved, totalShipsArrived);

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
            SimulationMode = _options.SimulationMode,
            DtSeconds = _options.DtSeconds,
            Metrics = _metrics?.Snapshot(),
        };
    }

    private TickBundleMeta BuildTickMeta(long currentTurn, long elapsedMs, bool includeClock)
    {
        var nextMs = Interlocked.Read(ref _nextAutoTickUnixMs);
        DateTimeOffset? nextTickUtc = nextMs > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(nextMs)
            : null;
        return new TickBundleMeta(
            currentTurn,
            DateTimeOffset.UtcNow,
            nextTickUtc,
            elapsedMs,
            ConservationBalanced: null)
        {
            IncludeClock = includeClock,
        };
    }
}
