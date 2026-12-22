using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 50: материализует позиции планет по орбитам и привязанных к ним объектов
/// одной транзакцией. В realtime шаг по умолчанию 60 с (Simulation:OrbitStepSeconds),
/// в пошаговом/тестовом режиме — 3600 с. Позиция — чистая функция абсолютного времени.
/// </summary>
public sealed class OrbitalMotionPhase : IServerTurnPhase
{
    public int Order => 50;

    private readonly WorldRepository? _world;
    private readonly TurnStateRepository? _turns;
    private readonly SpatialGrid? _grid;
    private readonly GlyphCodec? _codec;
    private readonly SimulationOptions? _options;
    private readonly NavigationRepository? _nav;

    public OrbitalMotionPhase(
        WorldRepository? world = null,
        TurnStateRepository? turns = null,
        SpatialGrid? grid = null,
        GlyphCodec? codec = null,
        SimulationOptions? options = null,
        NavigationRepository? nav = null)
    {
        _world = world;
        _turns = turns;
        _grid = grid;
        _codec = codec;
        _options = options;
        _nav = nav;
    }

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_world == null || _turns == null)
            return;

        var simSeconds = Math.Max(0, context.SimSeconds);
        var realtime = _options != null
            && string.Equals(_options.SimulationMode, "realtime", StringComparison.Ordinal);
        var stepSeconds = realtime
            ? Math.Max(1, _options!.OrbitStepSeconds)
            : OrbitMath.SecondsPerGameHour;
        var step = (simSeconds / stepSeconds) * stepSeconds;
        if (step <= 0)
            return;

        var lastStep = await _turns.GetOrbitLastStepSecondsAsync(ct);
        if (step <= lastStep)
            return;

        var rows = (await _world.GetOrbitRowsAsync(ct)).ToList();
        var positions = new Dictionary<long, (long X, long Y)>();
        var templates = new Dictionary<long, string>();
        foreach (var row in rows)
        {
            positions[row.Id] = (row.X, row.Y);
            templates[row.Id] = row.TemplateName;
        }

        var activeShipIds = _nav != null
            ? (await _nav.GetActiveCourseDetailsAsync(ct)).Select(course => course.ShipId).ToHashSet()
            : new HashSet<long>();

        var planetIds = new HashSet<long>();

        // 1. Планеты: позиция считается от звезды по абсолютному времени (в секундах).
        foreach (var row in rows)
        {
            if (!OrbitStateJson.TryRead(row.State, out var orbit)
                || orbit == null
                || orbit.Validate().Count > 0)
                continue;
            if (!positions.TryGetValue(orbit.StarId, out var star))
                continue;

            var (newX, newY) = OrbitMath.PositionAtSeconds(star.X, star.Y, orbit, simSeconds);
            positions[row.Id] = (newX, newY);
            planetIds.Add(row.Id);
        }

        // 2. Якоря: несколько проходов для вложенных цепочек (станция → база/модуль).
        var anchors = new List<(long Id, AnchorSpec Anchor)>();
        foreach (var row in rows)
        {
            if (planetIds.Contains(row.Id))
                continue;
            if (AnchorStateJson.TryRead(row.State, out var anchor) && anchor != null)
                anchors.Add((row.Id, anchor));
        }
        for (var pass = 0; pass < 16 && anchors.Count > 0; pass++)
        {
            var changed = false;
            foreach (var (id, anchor) in anchors)
            {
                // Корабль с активным курсом не тащим за планетой: он летит сам.
                if (activeShipIds.Contains(id) && MiningMath.IsPlayerShip(templates.GetValueOrDefault(id, "")))
                    continue;
                if (!positions.TryGetValue(anchor.EntityId, out var target))
                    continue;
                var next = (target.X + anchor.Dx, target.Y + anchor.Dy);
                if (positions[id] == next)
                    continue;
                positions[id] = next;
                changed = true;
            }
            if (!changed)
                break;
        }

        // Один move на сущность: планета с anchor не задваивается.
        var moves = new List<(long Id, long X, long Y)>();
        foreach (var row in rows)
        {
            var current = positions[row.Id];
            if (current.X != row.X || current.Y != row.Y)
                moves.Add((row.Id, current.X, current.Y));
        }

        var discoveries = new List<(long EntityId, long X, long Y, string Glyph)>();
        if (_codec != null && moves.Count > 0)
        {
            var movedIds = moves.Select(move => move.Id).ToArray();
            var discoveredIds = await _world.GetDiscoveredEntityIdsAsync(movedIds, ct);
            var discovered = discoveredIds.ToHashSet();
            foreach (var (id, x, y) in moves)
            {
                if (discovered.Contains(id))
                    discoveries.Add((id, x, y, _codec.EncodeStable(x, y)));
            }
        }

        var hour = simSeconds / OrbitMath.SecondsPerGameHour;
        await _world.ApplyOrbitMovesAsync(moves, discoveries, hour, ct, step);
        if (moves.Count == 0)
            return;

        if (_grid != null)
        {
            foreach (var (id, x, y) in moves)
                _grid.Upsert(id, x, y, templates.GetValueOrDefault(id, "Entity"));
        }

        if (_nav != null)
        {
            var planetPositions = moves
                .Where(move => planetIds.Contains(move.Id))
                .ToDictionary(move => move.Id, move => (move.X, move.Y));
            if (planetPositions.Count > 0)
                await _nav.RetargetCoursesAsync(planetPositions, ct);
        }

        // Смонтированные модули летят синхронно со своими кораблями-носителями.
        foreach (var (id, x, y) in moves)
        {
            var template = templates.GetValueOrDefault(id, "");
            if (!MiningMath.IsPlayerShip(template))
                continue;
            var moduleIds = await _world.SyncMountedModuleCoordsAsync(id, x, y, ct);
            if (_grid != null)
            {
                foreach (var moduleId in moduleIds)
                    _grid.Upsert(moduleId, x, y, EntityTemplates.ShipModule);
            }
        }

        if (context.Realtime != null)
        {
            context.Realtime.Enqueue(
                RealtimeStreams.WorldClock,
                context.CurrentTurn,
                RealtimeEventTypes.WorldOrbitsUpdated,
                new WorldOrbitsUpdatedPayload
                {
                    SimSeconds = simSeconds,
                    MovedCount = moves.Count,
                });
        }
    }
}
