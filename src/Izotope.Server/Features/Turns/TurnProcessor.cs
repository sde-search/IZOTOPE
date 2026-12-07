using Izotope.Core.Turns;
using Izotope.Infrastructure.Postgres;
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
    private long _nextAutoTickUnixMs;

    public TurnProcessor(
        TurnOptions options,
        ILogger<TurnProcessor> logger,
        IEnumerable<IServerTurnPhase> phases,
        TurnStateRepository? turnRepo = null,
        TurnPhaseLogRepository? phaseLog = null)
    {
        _options = options;
        _logger = logger;
        _phases = phases.OrderBy(p => p.Order).ToList();
        _phaseOrders = _phases.Select(p => p.Order).ToArray();
        _turnRepo = turnRepo;
        _phaseLog = phaseLog;
    }

    public void SetNextAutoTickUtc(DateTimeOffset nextUtc)
    {
        Interlocked.Exchange(ref _nextAutoTickUnixMs, nextUtc.ToUnixTimeMilliseconds());
    }

    public async Task<TickResultDto> ProcessTicksAsync(int count, string source, CancellationToken ct = default)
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
                var openTurn = await _turnRepo.GetCurrentTurnAsync(ct);
                var logged = _phaseLog != null
                    ? await _phaseLog.GetCompletedOrdersAsync(openTurn, ct)
                    : new HashSet<int>();

                long currentTurn;
                IReadOnlySet<int> done;
                if (TurnPhaseGate.ShouldResumeOpenTurn(logged, _phaseOrders))
                {
                    currentTurn = openTurn;
                    done = logged;
                }
                else
                {
                    currentTurn = await _turnRepo.IncrementTurnAsync(ct);
                    done = new HashSet<int>();
                }

                var ctx = new TurnTickContext(currentTurn);
                await TurnPhaseGate.RunPendingAsync(
                    _phases,
                    phase => phase.Order,
                    done,
                    (phase, token) => phase.ExecuteAsync(ctx, token),
                    async (order, token) =>
                    {
                        if (_phaseLog != null)
                            await _phaseLog.MarkCompletedAsync(currentTurn, order, token);
                    },
                    ct);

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
        };
    }
}
