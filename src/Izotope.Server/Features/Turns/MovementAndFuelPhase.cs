using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 100: проверка/списание топлива в полёте, шаг движения (target / heading) и фиксация прибытия.
/// </summary>
public sealed class MovementAndFuelPhase : IServerTurnPhase
{
    public int Order => 100;

    private readonly NavigationRepository? _navRepo;
    private readonly FuelTurnHandler? _fuelHandler;
    private readonly ExploredSectorRepository? _exploredRepo;
    private readonly PlayerEventRepository? _eventsRepo;
    private readonly GlyphCodec? _codec;

    public MovementAndFuelPhase(
        NavigationRepository? navRepo = null,
        FuelTurnHandler? fuelHandler = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null)
    {
        _navRepo = navRepo;
        _fuelHandler = fuelHandler;
        _exploredRepo = exploredRepo;
        _eventsRepo = eventsRepo;
        _codec = codec;
    }

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_navRepo == null) return;

        var activeCourses = await _navRepo.GetActiveCourseDetailsAsync(ct);
        foreach (var c in activeCourses)
        {
            if (_fuelHandler != null && !await _fuelHandler.TryBurnForFlightAsync(c.ShipId, context.CurrentTurn, ct))
            {
                await _navRepo.UpdateShipStepAsync(c.ShipId, c.X, c.Y, arrived: true, nextRemainingHours: null, ct);
                continue;
            }

            context.MovedShipIds.Add(c.ShipId);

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

            context.ShipsMoved++;
            await _navRepo.UpdateShipStepAsync(c.ShipId, step.NewX, step.NewY, step.Arrived, nextRemaining, ct);

            if (step.Arrived)
            {
                context.ShipsArrived++;
                if (_exploredRepo != null)
                    await _exploredRepo.MarkExploredAsync(step.NewX, step.NewY, null, context.CurrentTurn, ct);

                if (_eventsRepo != null && _codec != null)
                {
                    var glyph = _codec.EncodeStable(step.NewX, step.NewY);
                    var msg = c.Mode == "heading"
                        ? $"Полёт по азимуту {c.HeadingDeg}° завершён. Текущий сектор: {glyph}"
                        : $"Прибытие в сектор {glyph}. Корабль перешёл в дрейф.";
                    await _eventsRepo.AppendByShipAsync(c.ShipId, context.CurrentTurn, "arrival", msg, ct);
                }
            }
        }
    }
}
