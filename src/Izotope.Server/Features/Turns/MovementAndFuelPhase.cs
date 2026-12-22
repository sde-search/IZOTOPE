using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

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
    private readonly IServiceProvider? _services;
    private readonly SpatialGrid? _grid;
    private readonly SimulationAccumulatorStore? _accumulators;
    private readonly WorldRepository? _worldRepo;
    private readonly PlayerDiscoveryRepository? _discoveryRepo;
    private readonly PlayerRepository? _playerRepo;
    private readonly EntityCommandGate? _gate;

    public MovementAndFuelPhase(
        NavigationRepository? navRepo = null,
        IEnumerable<IFlightFuelBurner>? fuelBurners = null,
        ExploredSectorRepository? exploredRepo = null,
        PlayerEventRepository? eventsRepo = null,
        GlyphCodec? codec = null,
        IShipStatsProvider? shipStats = null,
        INotificationService? notifications = null,
        IServiceProvider? services = null,
        SpatialGrid? grid = null,
        SimulationAccumulatorStore? accumulators = null,
        WorldRepository? worldRepo = null,
        PlayerDiscoveryRepository? discoveryRepo = null,
        PlayerRepository? playerRepo = null,
        EntityCommandGate? gate = null)
    {
        _navRepo = navRepo;
        _fuelBurners = fuelBurners?.ToList() ?? [];
        _exploredRepo = exploredRepo;
        _eventsRepo = eventsRepo;
        _codec = codec;
        _shipStats = shipStats;
        _notifications = notifications;
        _services = services;
        _grid = grid;
        _accumulators = accumulators;
        _worldRepo = worldRepo;
        _discoveryRepo = discoveryRepo;
        _playerRepo = playerRepo;
        _gate = gate;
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
        if (context.DtSeconds != IntegerRateAccumulator.SecondsPerHour)
        {
            await ExecuteRealtimeAsync(context, ct);
            return;
        }

        var activeCourses = await _navRepo.GetActiveCourseDetailsAsync(ct);
        foreach (var c in activeCourses)
        {
            using var lease = _gate != null ? await _gate.AcquireAsync(c.ShipId, ct) : null;
            if (_gate != null && !await IsStillActiveAsync(c.ShipId, ct))
                continue;

            if (!await TryBurnAsync(c.ShipId, context.CurrentTurn, ct))
            {
                await _navRepo.UpdateShipStepAsync(c.ShipId, c.X, c.Y, arrived: true, nextRemainingHours: null, ct);
                await TryAnchorAfterStopAsync(c.ShipId, c.X, c.Y, ct);
                _grid?.Upsert(c.ShipId, c.X, c.Y, "Ship");
                _ = _notifications?.NotifyAsync(
                    $"🛑 Корабль #{c.ShipId} остановился: топливо исчерпано, перешёл в дрейф.");
                EmitNav(context, c.ShipId, c.X, c.Y, null, null, "idle", null, null, 0, 0);
                await EmitFuelAsync(context, c.ShipId, ct);
                continue;
            }

            context.MovedShipIds.Add(c.ShipId);

            var speed = await ResolveSpeedAsync(c.ShipId, c.Speed, _shipStats, ct);
            if (!CanMove(speed))
            {
                EmitNav(context, c.ShipId, c.X, c.Y, c.TargetX, c.TargetY, c.Mode,
                    c.HeadingDeg, c.RemainingHours, speed, speed);
                await EmitFuelAsync(context, c.ShipId, ct);
                continue;
            }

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
            _grid?.Upsert(c.ShipId, step.NewX, step.NewY, "Ship");
            await SyncMountedModulesAsync(c.ShipId, step.NewX, step.NewY, ct);
            if (step.Arrived)
            {
                EmitNav(context, c.ShipId, step.NewX, step.NewY, null, null,
                    "idle", null, null, speed, speed);
            }
            else
            {
                EmitNav(context, c.ShipId, step.NewX, step.NewY,
                    c.Mode == "target" ? c.TargetX : null,
                    c.Mode == "target" ? c.TargetY : null,
                    c.Mode, c.HeadingDeg, nextRemaining, speed, speed);
            }
            await EmitFuelAsync(context, c.ShipId, ct);

            if (step.Arrived)
            {
                if (!await TryAutoLandOnArrivalAsync(c, step.NewX, step.NewY, context.CurrentTurn, ct))
                    await TryAnchorAfterStopAsync(c.ShipId, step.NewX, step.NewY, ct);
                context.ShipsArrived++;
                if (_exploredRepo != null)
                    await _exploredRepo.MarkExploredAsync(step.NewX, step.NewY, null, context.CurrentTurn, ct);
                await RecordArrivalDiscoveryAsync(c.ShipId, step.NewX, step.NewY, ct);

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

    private async Task ExecuteRealtimeAsync(TurnTickContext context, CancellationToken ct)
    {
        var activeCourses = await _navRepo!.GetActiveCourseDetailsAsync(ct);
        foreach (var c in activeCourses)
        {
            using var lease = _gate != null ? await _gate.AcquireAsync(c.ShipId, ct) : null;
            if (_gate != null && !await IsStillActiveAsync(c.ShipId, ct))
                continue;

            if (!await TryBurnDtAsync(c.ShipId, context, ct))
            {
                await _navRepo.UpdateShipStepAsync(c.ShipId, c.X, c.Y, arrived: true, nextRemainingHours: null, ct);
                await TryAnchorAfterStopAsync(c.ShipId, c.X, c.Y, ct);
                _grid?.Upsert(c.ShipId, c.X, c.Y, "Ship");
                _ = _notifications?.NotifyAsync(
                    $"🛑 Корабль #{c.ShipId} остановился: топливо исчерпано, перешёл в дрейф.");
                EmitNav(context, c.ShipId, c.X, c.Y, null, null, "idle", null, null, 0, 0);
                await EmitFuelAsync(context, c.ShipId, ct);
                continue;
            }

            context.MovedShipIds.Add(c.ShipId);
            var speed = await ResolveSpeedAsync(c.ShipId, c.Speed, _shipStats, ct);
            if (!CanMove(speed))
                continue;

            var acc = _accumulators?.Get(c.ShipId) ?? new AccumulatorState();
            NavigationStepResult step;
            long? nextRemainingHours = c.RemainingHours;
            long? nextRemainingSeconds = null;
            if (c.Mode == "heading" && c.HeadingDeg.HasValue)
            {
                var remSeconds = c.RemainingSeconds ?? (c.RemainingHours ?? 1) * 3600;
                step = NavigationMath.CalculateHeadingStepWithDt(
                    c.X, c.Y, c.HeadingDeg.Value, speed, remSeconds,
                    context.DtSeconds, acc.HeadingRemX, acc.HeadingRemY);
                nextRemainingSeconds = step.Arrived ? null : step.RemainingSeconds;
                nextRemainingHours = step.Arrived
                    ? null
                    : Math.Max(1, (step.RemainingSeconds + 3599) / 3600);
                _accumulators?.Update(c.ShipId, s =>
                {
                    s.HeadingRemX = step.RemainderX;
                    s.HeadingRemY = step.RemainderY;
                });
            }
            else
            {
                step = NavigationMath.CalculateStepWithDt(
                    c.X, c.Y, c.TargetX, c.TargetY, speed, context.DtSeconds,
                    acc.DistRemainder, -1, acc.HeadingRemX, acc.HeadingRemY);
                _accumulators?.Update(c.ShipId, s =>
                {
                    s.DistRemainder = step.DistRemainder;
                    s.HeadingRemX = step.RemainderX;
                    s.HeadingRemY = step.RemainderY;
                });
            }

            var moved = step.NewX != c.X || step.NewY != c.Y || step.Arrived;
            if (moved)
            {
                context.ShipsMoved++;
                await _navRepo.UpdateShipStepAsync(
                    c.ShipId, step.NewX, step.NewY, step.Arrived,
                    nextRemainingHours, nextRemainingSeconds, ct);
                _grid?.Upsert(c.ShipId, step.NewX, step.NewY, "Ship");
                await SyncMountedModulesAsync(c.ShipId, step.NewX, step.NewY, ct);
                EmitNav(context, c.ShipId, step.NewX, step.NewY,
                    step.Arrived || c.Mode != "target" ? null : c.TargetX,
                    step.Arrived || c.Mode != "target" ? null : c.TargetY,
                    step.Arrived ? "idle" : c.Mode,
                    step.Arrived ? null : c.HeadingDeg,
                    step.Arrived ? null : nextRemainingHours,
                    speed, speed);
            }

            if (!step.Arrived) continue;
            if (!await TryAutoLandOnArrivalAsync(c, step.NewX, step.NewY, context.CurrentTurn, ct))
                await TryAnchorAfterStopAsync(c.ShipId, step.NewX, step.NewY, ct);
            context.ShipsArrived++;
            if (_exploredRepo != null)
                await _exploredRepo.MarkExploredAsync(step.NewX, step.NewY, null, context.CurrentTurn, ct);
            await RecordArrivalDiscoveryAsync(c.ShipId, step.NewX, step.NewY, ct);
            var glyph = _codec?.EncodeStable(step.NewX, step.NewY);
            if (_eventsRepo != null && glyph != null)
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

    private async Task<bool> IsStillActiveAsync(long shipId, CancellationToken ct)
    {
        var fresh = await _navRepo!.GetFullStatusAsync(shipId, ct);
        return fresh != null && !string.Equals(fresh.Mode, "idle", StringComparison.Ordinal);
    }

    private async Task RecordArrivalDiscoveryAsync(long shipId, long x, long y, CancellationToken ct)
    {
        if (_worldRepo == null || _discoveryRepo == null || _codec == null)
            return;

        var ship = await _worldRepo.GetEntityWithSlotsAsync(shipId, ct);
        var playerId = ship?.ControllerPlayerId;
        if (playerId == null && _playerRepo != null)
            playerId = (await _playerRepo.FindByShipEntityIdAsync(shipId, ct))?.Id;
        if (playerId == null)
            return;

        var atPoint = await _worldRepo.FindAtAsync(x, y, ct);
        foreach (var entity in atPoint)
        {
            if (entity.Id == shipId)
                continue;
            if (EntityTemplates.HasCapability(entity.TemplateName, EntityCapabilities.CanMove))
                continue;
            var glyph = _codec.EncodeStable(entity.X, entity.Y);
            var snapshotJson = RadarCompositionSnapshotBuilder.BuildSnapshotJson(entity);
            var displayName = string.IsNullOrWhiteSpace(entity.DisplayName) ? null : entity.DisplayName;
            await _discoveryRepo.RecordIfStaticAsync(
                playerId.Value, entity.Id, entity.TemplateName,
                entity.X, entity.Y, glyph,
                displayName, snapshotJson, DateTimeOffset.UtcNow, ct);
        }
    }

    private async Task<bool> TryBurnDtAsync(
        long shipId,
        TurnTickContext context,
        CancellationToken ct)
    {
        foreach (var burner in _fuelBurners)
        {
            if (burner is IRealtimeFlightFuelBurner realtimeBurner)
            {
                if (!await realtimeBurner.TryBurnForFlightDtAsync(
                        shipId, context.CurrentTurn, context.DtSeconds,
                        context.ServerUtc, _accumulators, ct))
                    return false;
            }
            else if (!await burner.TryBurnForFlightAsync(shipId, context.CurrentTurn, ct))
            {
                return false;
            }
        }

        return true;
    }

    // Issue #9: расход через IFlightFuelBurner, не FuelTurnHandler
    private async Task<bool> TryBurnAsync(long shipId, long turn, CancellationToken ct)
    {
        foreach (var burner in _fuelBurners)
        {
            // Issue #19: при пустом fill фаза останавливает корабль (дрейф); установленная ячейка 101 входит в fill.
            if (!await burner.TryBurnForFlightAsync(shipId, turn, ct))
                return false;
        }

        return true;
    }

    private async Task<bool> TryAutoLandOnArrivalAsync(
        ActiveCourseRecord course,
        long x,
        long y,
        long turn,
        CancellationToken ct)
    {
        if (_worldRepo == null
            || !string.Equals(course.Mode, "target", StringComparison.Ordinal)
            || course.TargetEntityId is not long planetId)
            return false;

        var planet = await _worldRepo.GetEntityWithSlotsAsync(planetId, ct);
        if (planet == null || !MiningMath.IsPlanet(planet.TemplateName))
            return false;

        var moduleIds = await _worldRepo.SetLandedWithCoordsAsync(
            course.ShipId, planet.Id, planet.X, planet.Y, ct);
        _grid?.Upsert(course.ShipId, planet.X, planet.Y, "Ship");
        if (_grid != null)
        {
            foreach (var moduleId in moduleIds)
                _grid.Upsert(moduleId, planet.X, planet.Y, EntityTemplates.ShipModule);
        }

        var name = string.IsNullOrWhiteSpace(planet.DisplayName)
            ? planet.TemplateName
            : planet.DisplayName.Trim();
        if (_eventsRepo != null)
        {
            await _eventsRepo.AppendByShipAsync(
                course.ShipId, turn, "land",
                $"Корабль #{course.ShipId} совершил посадку на планету «{name}».", ct);
        }
        if (_notifications != null)
            _ = _notifications.NotifyAsync($"🛬 Корабль #{course.ShipId} совершил посадку на планету «{name}».");
        return true;
    }

    private async Task TryAnchorAfterStopAsync(long shipId, long x, long y, CancellationToken ct)
    {
        if (_worldRepo == null)
            return;
        await _worldRepo.TryAnchorNearPlanetAsync(shipId, x, y, ct);
    }

    private async Task SyncMountedModulesAsync(long shipId, long x, long y, CancellationToken ct)
    {
        if (_worldRepo == null)
            return;
        var moduleIds = await _worldRepo.SyncMountedModuleCoordsAsync(shipId, x, y, ct);
        if (_grid == null || moduleIds.Count == 0)
            return;
        foreach (var moduleId in moduleIds)
            _grid.Upsert(moduleId, x, y, EntityTemplates.ShipModule);
    }

    private void EmitNav(
        TurnTickContext context,
        long shipId,
        long x,
        long y,
        long? targetX,
        long? targetY,
        string mode,
        int? headingDeg,
        long? remainingHours,
        long speed,
        long maxSpeed)
    {
        if (context.Realtime == null || _codec == null)
            return;
        context.Realtime.Enqueue(
            RealtimeStreams.Entity(shipId),
            context.CurrentTurn,
            RealtimeEventTypes.NavUpdated,
            RealtimePayloadBuilder.BuildNavUpdated(
                shipId, _codec, x, y, targetX, targetY, mode,
                headingDeg, remainingHours, speed, maxSpeed));
    }

    private async Task EmitFuelAsync(TurnTickContext context, long shipId, CancellationToken ct)
    {
        if (context.Realtime == null || _services == null)
            return;
        var world = _services.GetService<WorldRepository>();
        var ledger = _services.GetService<ILedgerService>();
        if (world == null || ledger == null)
            return;
        var fuelProfile = _services.GetService<ShipFuelProfile>();
        var antennaRepo = _services.GetService<AntennaRepository>();
        var payload = await RealtimePayloadBuilder.BuildFuelUpdatedAsync(
            shipId, world, ledger, null, _shipStats, fuelProfile, _navRepo, antennaRepo, ct);
        if (payload != null)
        {
            context.Realtime.Enqueue(
                RealtimeStreams.Entity(shipId),
                context.CurrentTurn,
                RealtimeEventTypes.FuelUpdated,
                payload);
        }
    }
}
