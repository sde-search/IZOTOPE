using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 50: раз в игровой час (3600 с симуляции) материализует позиции планет
/// по орбитам и привязанных к ним построек одной транзакцией.
/// Позиция — чистая функция абсолютного времени, поэтому рестарт и догоняющий
/// тик не накапливают дрейф.
/// </summary>
public sealed class OrbitalMotionPhase : IServerTurnPhase
{
    public int Order => 50;

    private readonly WorldRepository? _world;
    private readonly TurnStateRepository? _turns;
    private readonly SpatialGrid? _grid;
    private readonly GlyphCodec? _codec;

    public OrbitalMotionPhase(
        WorldRepository? world = null,
        TurnStateRepository? turns = null,
        SpatialGrid? grid = null,
        GlyphCodec? codec = null)
    {
        _world = world;
        _turns = turns;
        _grid = grid;
        _codec = codec;
    }

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_world == null || _turns == null)
            return;

        var simSeconds = Math.Max(0, context.SimSeconds);
        var hour = simSeconds / OrbitMath.SecondsPerGameHour;
        if (hour <= 0)
            return;

        var lastHour = await _turns.GetOrbitLastHourAsync(ct);
        if (hour <= lastHour)
            return;

        var rows = (await _world.GetOrbitRowsAsync(ct))
            .Where(row => !string.Equals(row.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
            .ToList();
        var positions = new Dictionary<long, (long X, long Y)>();
        var templates = new Dictionary<long, string>();
        foreach (var row in rows)
        {
            positions[row.Id] = (row.X, row.Y);
            templates[row.Id] = row.TemplateName;
        }

        var planetIds = new HashSet<long>();

        // 1. Планеты: позиция считается от звезды по абсолютному времени.
        foreach (var row in rows)
        {
            if (!OrbitStateJson.TryRead(row.State, out var orbit)
                || orbit == null
                || orbit.Validate().Count > 0)
                continue;
            if (!positions.TryGetValue(orbit.StarId, out var star))
                continue;

            var (newX, newY) = OrbitMath.Position(star.X, star.Y, orbit, simSeconds);
            positions[row.Id] = (newX, newY);
            planetIds.Add(row.Id);
        }

        // 2. Якоря: несколько проходов, чтобы вложенные цепочки
        // (станция → база) разрешились от итоговой позиции родителя.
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

        await _world.ApplyOrbitMovesAsync(moves, discoveries, hour, ct);
        if (moves.Count == 0)
            return;

        if (_grid != null)
        {
            foreach (var (id, x, y) in moves)
                _grid.Upsert(id, x, y, templates.GetValueOrDefault(id, "Entity"));
        }
    }
}
