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

        var rows = await _world.GetOrbitRowsAsync(ct);
        var positions = new Dictionary<long, (long X, long Y)>();
        var templates = new Dictionary<long, string>();
        foreach (var row in rows)
        {
            positions[row.Id] = (row.X, row.Y);
            templates[row.Id] = row.TemplateName;
        }

        var moves = new List<(long Id, long X, long Y)>();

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
            if (newX == row.X && newY == row.Y)
                continue;
            moves.Add((row.Id, newX, newY));
            positions[row.Id] = (newX, newY);
        }

        // 2. Привязанные к планете постройки: смещение от планеты сохраняется.
        foreach (var row in rows)
        {
            if (!AnchorStateJson.TryRead(row.State, out var anchor) || anchor == null)
                continue;
            if (!positions.TryGetValue(anchor.EntityId, out var target))
                continue;

            var newX = target.X + anchor.Dx;
            var newY = target.Y + anchor.Dy;
            if (newX == row.X && newY == row.Y)
                continue;
            moves.Add((row.Id, newX, newY));
            positions[row.Id] = (newX, newY);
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
