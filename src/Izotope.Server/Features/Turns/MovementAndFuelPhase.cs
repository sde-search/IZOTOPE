using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 100: проверка/списание топлива в полёте, шаг движения (target / heading) и фиксация прибытия.
/// </summary>
public sealed class MovementAndFuelPhase : IServerTurnPhase
{
    public int Order => 100;

    private readonly NavigationRepository? _navRepo;
    private readonly IReadOnlyList<IFlightFuelBurner> _fuelBurners;
    private readonly ExploredSectorRepository? _exploredRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly GlyphCodec? _codec;
    private readonly IShipStatsProvider? _shipStats;
    private readonly INotificationService? _notifications;

    public MovementAndFuelPhase(
        NavigationRepository? navRepo = null,
        IEnumerable<IFlightFuelBurner>? fuelBurners = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null,
        IShipStatsProvider? shipStats = null,
        INotificationService? notifications = null)
    {
        _navRepo = navRepo;
        _fuelBurners = fuelBurners?.ToList() ?? [];
        _exploredRepo = exploredRepo;
        _eventsRepo = eventsRepo;
        _codec = codec;
        _shipStats = shipStats;
        _notifications = notifications;
    }

    /// <summary>Актуальная скорость с учётом свойства; без провайдера — сохранённая в курсе.</summary>
    public static async Task<long> ResolveSpeedAsync(
        long shipId,
        long savedSpeed,
        IShipStatsProvider? shipStats,
        CancellationToken ct = default)
    {
        if (shipStats == null)
            return savedSpeed;
        return (await shipStats.GetShipStatsAsync(shipId, ct)).MaxSpeed;
    }

    public static bool CanMove(long speed) => speed > 0;

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_navRepo == null) return;

        var activeCourses = await _navRepo.GetActiveCourseDetailsAsync(ct);
        foreach (var c in activeCourses)
        {
            if (!await TryBurnAsync(c.ShipId, context.CurrentTurn, ct))
            {
                await _navRepo.UpdateShipStepAsync(c.ShipId, c.X, c.Y, arrived: true, nextRemainingHours: null, ct);
                _ = _notifications?.NotifyAsync(
                    $"🛑 Корабль #{c.ShipId} остановился: топливо исчерпано, перешёл в дрейф.");
                continue;
            }

            context.MovedShipIds.Add(c.ShipId);

            var speed = await ResolveSpeedAsync(c.ShipId, c.Speed, _shipStats, ct);
            if (!CanMove(speed))
                continue;

            NavigationStepResult step;
            long? nextRemaining = null;

            if (c.Mode == "heading" && c.HeadingDeg.HasValue)
            {
                var rem = c.RemainingHours ?? 1;
                step = NavigationMath.CalculateHeadingStep(c.X, c.Y, c.HeadingDeg.Value, speed, rem);
                nextRemaining = step.Arrived ? null : Math.Max(0, rem - 1);
            }
            else
            {
                step = NavigationMath.CalculateStep(c.X, c.Y, c.TargetX, c.TargetY, speed);
            }

            context.ShipsMoved++;
            await _navRepo.UpdateShipStepAsync(c.ShipId, step.NewX, step.NewY, step.Arrived, nextRemaining, ct);

            if (step.Arrived)
            {
                context.ShipsArrived++;
                if (_exploredRepo != null)
                    await _exploredRepo.MarkExploredAsync(step.NewX, step.NewY, null, context.CurrentTurn, ct);

                var glyph = _codec?.EncodeStable(step.NewX, step.NewY);
                if (_eventsRepo != null && _codec != null && glyph != null)
                {
                    var msg = c.Mode == "heading"
                        ? $"Полёт по азимуту {c.HeadingDeg}° завершён. Текущий сектор: {glyph}"
                        : $"Прибытие в сектор {glyph}. Корабль перешёл в дрейф.";
                    await _eventsRepo.AppendByShipAsync(c.ShipId, context.CurrentTurn, "arrival", msg, ct);
                }

                if (_notifications != null && glyph != null)
                {
                    var text = c.Mode == "heading"
                        ? $"🛑 Корабль #{c.ShipId} остановился: полёт по азимуту {c.HeadingDeg}° завершён. Сектор {glyph}."
                        : $"🏁 Корабль #{c.ShipId} достиг цели: прибытие в сектор {glyph}.";
                    _ = _notifications.NotifyAsync(text);
                }
            }
        }
    }

    // Issue #9: расход через IFlightFuelBurner, не FuelTurnHandler
    private async Task<bool> TryBurnAsync(long shipId, long turn, CancellationToken ct)
    {
        foreach (var burner in _fuelBurners)
        {
            // Issue #19: при пустом fill фаза останавливает корабль (дрейф), даже если Protium есть в установленной ячейке.
            if (!await burner.TryBurnForFlightAsync(shipId, turn, ct))
                return false;
        }

        return true;
    }
}
