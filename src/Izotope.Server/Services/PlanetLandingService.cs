using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

/// <summary>Посадка на планету и взлёт на орбиту: state["landed"], state["anchor"], координаты и модули.</summary>
public sealed class PlanetLandingService
{
    private readonly WorldRepository? _world;
    private readonly NavigationRepository? _navRepo;
    private readonly EntityCommandGate? _gate;
    private readonly PlayerEventRepository? _events;
    private readonly PlayerDiscoveryRepository? _discovery;
    private readonly GlyphCodec? _codec;
    private readonly SpatialGrid? _grid;
    private readonly TurnStateRepository? _turns;
    private readonly IRealtimeBuffer? _realtime;

    public PlanetLandingService(
        WorldRepository? world = null,
        NavigationRepository? navRepo = null,
        EntityCommandGate? gate = null,
        PlayerEventRepository? events = null,
        PlayerDiscoveryRepository? discovery = null,
        GlyphCodec? codec = null,
        SpatialGrid? grid = null,
        TurnStateRepository? turns = null,
        IRealtimeBuffer? realtime = null)
    {
        _world = world;
        _navRepo = navRepo;
        _gate = gate;
        _events = events;
        _discovery = discovery;
        _codec = codec;
        _grid = grid;
        _turns = turns;
        _realtime = realtime;
    }

    public sealed record PlanetActionOutcome(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        long EntityId = 0,
        string PlanetStatus = "space",
        long? PlanetId = null,
        string? PlanetName = null);

    public async Task<PlanetActionOutcome> LandAsync(
        long shipId,
        long playerId,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_world == null || _navRepo == null)
            return new PlanetActionOutcome(503, "PostgreSQL не подключён");
        using var lease = _gate != null ? await _gate.AcquireAsync(shipId, ct) : null;

        var entity = await _world.GetEntityWithSlotsAsync(shipId, ct);
        if (entity == null)
            return new PlanetActionOutcome(404, "Корабль не найден.");
        if (!EntityTemplates.HasCapability(entity.TemplateName, EntityCapabilities.CanMove))
            return new PlanetActionOutcome(400, "Сущность не является кораблём.", "invalid_ship");
        var status = await _navRepo.GetFullStatusAsync(shipId, ct);
        if (status == null)
            return new PlanetActionOutcome(404, "Корабль не найден.");
        if (!string.Equals(status.Mode, "idle", StringComparison.Ordinal))
            return new PlanetActionOutcome(409, "Корабль уже в пути, посадка невозможна.", "in_transit");

        var planet = await _world.FindNearbyPlanetAsync(status.X, status.Y, PlanetLandingMath.OrbitRadius, ct);
        if (planet == null)
            return new PlanetActionOutcome(409, "Нет планеты в радиусе орбиты.", "no_planet_in_orbit");

        var moduleIds = await _world.SetLandedWithCoordsAsync(shipId, planet.Id, planet.X, planet.Y, ct);
        _grid?.Upsert(shipId, planet.X, planet.Y, EntityTemplates.Ship);
        if (_grid != null)
        {
            foreach (var moduleId in moduleIds)
                _grid.Upsert(moduleId, planet.X, planet.Y, EntityTemplates.ShipModule);
        }

        var planetName = DisplayNameOf(planet);
        if (_codec != null && _discovery != null)
        {
            var glyph = _codec.EncodeStable(planet.X, planet.Y);
            await _discovery.RecordIfStaticAsync(
                playerId, planet.Id, planet.TemplateName, planet.X, planet.Y, glyph, ct);
        }

        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        if (_events != null)
        {
            await _events.AppendAsync(
                playerId, turn, "land",
                $"Корабль #{shipId} совершил посадку на планету «{planetName}» (ID {planet.Id}).", ct);
        }

        EnqueueNav(shipId, planet.X, planet.Y, turn);
        return new PlanetActionOutcome(200, EntityId: shipId, PlanetStatus: "landed",
            PlanetId: planet.Id, PlanetName: planetName);
    }

    public async Task<PlanetActionOutcome> TakeoffAsync(
        long shipId,
        long playerId,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_world == null || _navRepo == null)
            return new PlanetActionOutcome(503, "PostgreSQL не подключён");
        using var lease = _gate != null ? await _gate.AcquireAsync(shipId, ct) : null;

        var entity = await _world.GetEntityWithSlotsAsync(shipId, ct);
        if (entity == null)
            return new PlanetActionOutcome(404, "Корабль не найден.");
        if (!EntityTemplates.HasCapability(entity.TemplateName, EntityCapabilities.CanMove))
            return new PlanetActionOutcome(400, "Сущность не является кораблём.", "invalid_ship");
        var status = await _navRepo.GetFullStatusAsync(shipId, ct);
        if (status == null)
            return new PlanetActionOutcome(404, "Корабль не найден.");
        if (!string.Equals(status.Mode, "idle", StringComparison.Ordinal))
            return new PlanetActionOutcome(409, "Корабль уже в пути.", "in_transit");
        if (!LandedStateJson.TryRead(entity.State, out var planetId) || !planetId.HasValue)
            return new PlanetActionOutcome(409, "Корабль не находится на планете.", "not_landed");

        var planet = await _world.GetEntityWithSlotsAsync(planetId.Value, ct);
        if (planet == null || !MiningMath.IsPlanet(planet.TemplateName))
            return new PlanetActionOutcome(409, "Планета посадки не найдена.", "not_landed");

        await _world.ClearLandedAsync(shipId, ct);
        if (!AnchorStateJson.TryRead(entity.State, out var anchor)
            || anchor == null
            || anchor.EntityId != planet.Id)
        {
            var dx = status.X - planet.X;
            var dy = status.Y - planet.Y;
            var nextAnchor = new AnchorSpec(planet.Id, dx, dy);
            if (nextAnchor.IsValid)
                await _world.SetAnchorAsync(shipId, nextAnchor, ct);
        }

        var planetName = DisplayNameOf(planet);
        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        if (_events != null)
        {
            await _events.AppendAsync(
                playerId, turn, "takeoff",
                $"Корабль #{shipId} совершил взлёт с планеты «{planetName}» на орбиту.", ct);
        }

        EnqueueNav(shipId, status.X, status.Y, turn);
        return new PlanetActionOutcome(200, EntityId: shipId, PlanetStatus: "orbit",
            PlanetId: planet.Id, PlanetName: planetName);
    }

    private void EnqueueNav(long shipId, long x, long y, long turn)
    {
        if (_realtime == null || _codec == null)
            return;
        _realtime.Enqueue(
            RealtimeStreams.Entity(shipId),
            turn,
            RealtimeEventTypes.NavUpdated,
            RealtimePayloadBuilder.BuildNavUpdated(
                shipId, _codec, x, y, null, null, "idle", null, null, 0, 0));
    }

    private static string DisplayNameOf(WorldEntityRecord entity) =>
        string.IsNullOrWhiteSpace(entity.DisplayName)
            ? entity.TemplateName
            : entity.DisplayName.Trim();
}
