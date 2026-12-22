using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Mechanics.Objects;
using Izotope.Server.Features.Navigation;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public sealed class PlanetLandingTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    private static readonly GlyphCodec Codec = new("planet-landing-test-secret");

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly HashSet<string> ForbiddenCoordinateFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "x", "y", "originX", "originY", "currentX", "currentY", "targetX", "targetY",
    };

    [Fact]
    public async Task Land_sets_landed_state_anchor_coords_and_module_sync()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 100, 0, controller: 1001, name: "Корабль"),
            Entity(20, EntityTemplates.Planet, 100, 10, controller: null, name: "Луна-1"),
            Entity(30, EntityTemplates.ShipModule, 100, 0, controller: 1001, parent: 10, name: "Сканер"),
        ]);

        var nav = new NavigationRepository(test.ConnectionString);
        var events = new PlayerEventRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var realtime = new RealtimeBuffer();
        var service = new PlanetLandingService(
            world, nav, new EntityCommandGate(), events, discovery, Codec, null, null, realtime);

        var result = await service.LandAsync(10, 1001, "land-1", CancellationToken.None);

        Assert.Equal(200, result.StatusCode);
        Assert.Equal(10, result.EntityId);
        Assert.Equal("landed", result.PlanetStatus);
        Assert.Equal(20, result.PlanetId);
        Assert.Equal("Луна-1", result.PlanetName);

        var ship = await world.GetEntityWithSlotsAsync(10);
        Assert.NotNull(ship);
        Assert.Equal(100, ship!.X);
        Assert.Equal(10, ship.Y);
        Assert.True(LandedStateJson.TryRead(ship.State, out var planetId));
        Assert.Equal(20, planetId);
        Assert.True(AnchorStateJson.TryRead(ship.State, out var anchor));
        Assert.Equal(20, anchor!.EntityId);
        Assert.Equal(0, anchor.Dx);
        Assert.Equal(0, anchor.Dy);

        var module = await world.GetEntityWithSlotsAsync(30);
        Assert.NotNull(module);
        Assert.Equal(100, module!.X);
        Assert.Equal(10, module.Y);

        var recorded = await discovery.GetAsync(1001, 20, CancellationToken.None);
        Assert.NotNull(recorded);
        Assert.Equal(Codec.EncodeStable(100, 10), recorded!.TargetGlyph);

        var landEvent = Assert.Single(await events.GetForPlayerAsync(1001), item => item.Kind == "land");
        Assert.Contains("Луна-1", landEvent.Message);

        var drained = realtime.Drain();
        Assert.Contains(drained, item => item.Type == RealtimeEventTypes.NavUpdated);
        foreach (var item in drained)
            AssertNoRawCoordinates(JsonSerializer.SerializeToElement(item.Payload, Json));
    }

    [Fact]
    public async Task Land_and_takeoff_fail_with_expected_statuses_and_codes()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(11, EntityTemplates.PlayerShip, 0, 0, controller: 1001, name: "В пути"),
            Entity(12, EntityTemplates.Base, 0, 0, controller: 1001),
            Entity(20, EntityTemplates.Planet, 1000, 0, controller: null, name: "Далеко"),
        ]);

        var nav = new NavigationRepository(test.ConnectionString);
        await nav.SetCourseAsync(11, 2000, 0, 5, CancellationToken.None);
        var service = new PlanetLandingService(world, nav, new EntityCommandGate(), null, null, Codec);

        var inTransit = await service.LandAsync(11, 1001, "land-busy", CancellationToken.None);
        Assert.Equal(409, inTransit.StatusCode);
        Assert.Equal("in_transit", inTransit.Code);

        var noPlanet = await service.LandAsync(10, 1001, "land-far", CancellationToken.None);
        Assert.Equal(409, noPlanet.StatusCode);
        Assert.Equal("no_planet_in_orbit", noPlanet.Code);

        var invalidShip = await service.LandAsync(12, 1001, "land-base", CancellationToken.None);
        Assert.Equal(400, invalidShip.StatusCode);
        Assert.Equal("invalid_ship", invalidShip.Code);

        var missing = await service.LandAsync(999, 1001, "land-missing", CancellationToken.None);
        Assert.Equal(404, missing.StatusCode);

        var notLanded = await service.TakeoffAsync(10, 1001, "takeoff-idle", CancellationToken.None);
        Assert.Equal(409, notLanded.StatusCode);
        Assert.Equal("not_landed", notLanded.Code);
        Assert.False(LandedStateJson.TryRead((await world.GetEntityWithSlotsAsync(10))!.State, out _));
    }

    [Fact]
    public async Task Takeoff_clears_landed_keeps_anchor_and_returns_orbit()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 100, 0, controller: 1001),
            Entity(20, EntityTemplates.Planet, 100, 10, controller: null, name: "Луна-1"),
        ]);

        var nav = new NavigationRepository(test.ConnectionString);
        var events = new PlayerEventRepository(test.ConnectionString);
        var realtime = new RealtimeBuffer();
        var service = new PlanetLandingService(
            world, nav, new EntityCommandGate(), events, null, Codec, null, null, realtime);

        var land = await service.LandAsync(10, 1001, "land-idem", CancellationToken.None);
        Assert.Equal(200, land.StatusCode);
        var takeoff = await service.TakeoffAsync(10, 1001, "takeoff-idem", CancellationToken.None);

        Assert.Equal(200, takeoff.StatusCode);
        Assert.Equal("orbit", takeoff.PlanetStatus);
        Assert.Equal(20, takeoff.PlanetId);
        Assert.Equal("Луна-1", takeoff.PlanetName);

        var entity = await world.GetEntityWithSlotsAsync(10);
        Assert.NotNull(entity);
        Assert.Equal(100, entity!.X);
        Assert.Equal(10, entity.Y);
        Assert.False(LandedStateJson.TryRead(entity.State, out _));
        Assert.True(AnchorStateJson.TryRead(entity.State, out var anchor));
        Assert.Equal(20, anchor!.EntityId);
        Assert.Equal(0, anchor.Dx);
        Assert.Equal(0, anchor.Dy);

        var status = await new PlanetStatusService().ResolveAsync(world, entity, CancellationToken.None);
        Assert.Equal("orbit", status.Status);
        Assert.Equal(20, status.PlanetId);
        Assert.Equal("Луна-1", status.PlanetName);

        var takeoffEvent = Assert.Single(await events.GetForPlayerAsync(1001), item => item.Kind == "takeoff");
        Assert.Contains("Луна-1", takeoffEvent.Message);
        Assert.Contains(realtime.Drain(), item => item.Type == RealtimeEventTypes.NavUpdated);
    }

    [Fact]
    public async Task Point_course_endpoint_saves_target_clears_landed_and_supports_idempotency()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var speedProperty = properties.Add(
                "Скорость", [SubstanceLedgers.Protium], "speed",
                new Dictionary<string, string> { ["base"] = "42", ["min"] = "1", ["max"] = "420" });
            var shipNode = new SlotNode
            {
                BlueprintId = "bp_ship_10",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
                },
            };
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: BlueprintSerializer.Serialize(shipNode),
                    properties: [speedProperty.Id],
                    state: "{\"landed\":{\"planetId\":20},\"anchor\":{\"entityId\":20,\"dx\":0,\"dy\":0}}"),
                Entity(20, EntityTemplates.Planet, 0, 10, controller: null, name: "Луна-2"),
                Entity(30, EntityTemplates.PlayerShip, 0, 0, controller: 1002),
            ]);

            var nav = new NavigationRepository(test.ConnectionString);
            var stats = new ShipStatsProvider(world, properties: properties);
            var mechanics = new MechanicRegistry([new SpeedMechanic()]);
            var events = new PlayerEventRepository(test.ConnectionString);
            var memory = new NavigationIdempotencyMemory();
            var gate = new EntityCommandGate();
            var tracker = new ActiveEntityTracker();
            var turns = new TurnStateRepository(test.ConnectionString);
            var realtime = new RealtimeBuffer();

            Task<IResult> CallAsync(
                string? entityId, int bearingMillideg, long distance, string idem)
            {
                var http = new DefaultHttpContext();
                http.Items["Player"] = Player;
                http.Request.Headers["Idempotency-Key"] = idem;
                return NavigationActionsEndpoint.HandlePointAsync(
                    http,
                    new NavigationPointRequest
                    {
                        EntityId = entityId,
                        BearingMillideg = bearingMillideg,
                        Distance = distance,
                    },
                    nav, world, properties, mechanics, stats, events, memory, Codec,
                    gate, tracker, turns, realtime);
            }

            var first = await CallAsync(null, 90_000, 1000, "k-ok");
            Assert.Equal(200, StatusOf(first));
            var firstJson = ValueJson(first);
            Assert.Equal("10", firstJson.GetProperty("entityId").GetString());
            Assert.Equal("target", firstJson.GetProperty("mode").GetString());
            Assert.Equal(90.0, firstJson.GetProperty("bearingDeg").GetDouble(), 3);
            Assert.Equal(1000, firstJson.GetProperty("distance").GetInt64());
            Assert.True(firstJson.GetProperty("speed").GetInt64() > 0);
            AssertNoRawCoordinates(firstJson);

            var status = await nav.GetFullStatusAsync(10, CancellationToken.None);
            Assert.Equal("target", status!.Mode);
            Assert.Equal(0, status.TargetX);
            Assert.Equal(1000, status.TargetY);
            Assert.Equal(Codec.EncodeStable(0, 1000), firstJson.GetProperty("targetGlyph").GetString());
            Assert.True(tracker.Has(10, ActiveFlags.InTransit));

            var afterPoint = await world.GetEntityWithSlotsAsync(10);
            using (var state = JsonDocument.Parse(afterPoint!.State))
            {
                Assert.False(state.RootElement.TryGetProperty("landed", out _));
                Assert.False(state.RootElement.TryGetProperty("anchor", out _));
            }

            var courseEvent = Assert.Single(await events.GetForPlayerAsync(1001), item => item.Kind == "course");
            Assert.Contains("90", courseEvent.Message);
            AssertNoRawCoordinates(JsonSerializer.SerializeToElement(
                realtime.Drain().First(item => item.Type == RealtimeEventTypes.NavUpdated).Payload, Json));

            // Повтор с тем же Idempotency-Key возвращает кэшированный ответ, хотя курс уже активен.
            var replay = await CallAsync(null, 180_000, 5000, "k-ok");
            Assert.Equal(200, StatusOf(replay));
            var unchanged = await nav.GetFullStatusAsync(10, CancellationToken.None);
            Assert.Equal(0, unchanged!.TargetX);
            Assert.Equal(1000, unchanged.TargetY);

            var busy = await CallAsync(null, 0, 100, "k-busy");
            Assert.Equal(409, StatusOf(busy));
            Assert.Equal("in_transit", ValueJson(busy).GetProperty("code").GetString());

            Assert.Equal(400, StatusOf(await CallAsync(null, 360_000, 100, "k-angle")));
            Assert.Equal(400, StatusOf(await CallAsync(null, 0, 0, "k-dist")));
            Assert.Equal(400, StatusOf(await CallAsync("abc", 0, 100, "k-id")));
            Assert.Equal(404, StatusOf(await CallAsync("99", 0, 100, "k-404")));

            // Отдельный свободный корабль без свойства speed получает 400.
            await world.BulkInsertAsync(
            [
                Entity(40, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            ]);
            Assert.Equal(400, StatusOf(await CallAsync("40", 0, 100, "k-nospeed")));
            Assert.Equal(403, StatusOf(await CallAsync("30", 0, 100, "k-foreign")));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Navigation_actions_endpoint_requires_bearer_idempotency_and_postgres()
    {
        var anonymous = new DefaultHttpContext();
        Assert.Equal(401, StatusOf(await NavigationActionsEndpoint.HandlePointAsync(
            anonymous, null, null, null, null, null, null, null, null, null, null, null, null, null)));
        Assert.Equal(401, StatusOf(await NavigationActionsEndpoint.HandleLandAsync(
            anonymous, null, null, null)));
        Assert.Equal(401, StatusOf(await NavigationActionsEndpoint.HandleTakeoffAsync(
            anonymous, null, null, null)));

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        Assert.Equal(400, StatusOf(await NavigationActionsEndpoint.HandlePointAsync(
            http, null, null, null, null, null, null, null, null, null, null, null, null, null)));
        Assert.Equal(400, StatusOf(await NavigationActionsEndpoint.HandleLandAsync(
            http, null, null, null)));
        Assert.Equal(400, StatusOf(await NavigationActionsEndpoint.HandleTakeoffAsync(
            http, null, null, null)));

        http.Request.Headers["Idempotency-Key"] = "k-missing";
        Assert.Equal(503, StatusOf(await NavigationActionsEndpoint.HandlePointAsync(
            http, null, null, null, null, null, null, null, null, null, null, null, null, null)));
        Assert.Equal(503, StatusOf(await NavigationActionsEndpoint.HandleLandAsync(
            http, null, null, null)));
        Assert.Equal(503, StatusOf(await NavigationActionsEndpoint.HandleTakeoffAsync(
            http, null, null, null)));
    }

    [Fact]
    public async Task Movement_phase_auto_lands_on_planet_arrival_but_not_when_fuel_empty()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(11, EntityTemplates.PlayerShip, 0, 0, controller: 1001, name: "Без топлива"),
            Entity(20, EntityTemplates.Planet, 5, 0, controller: null, name: "Луна-3"),
            Entity(30, EntityTemplates.ShipModule, 0, 0, controller: 1001, parent: 10),
        ]);

        var nav = new NavigationRepository(test.ConnectionString);
        await nav.SetCourseAsync(10, 5, 0, 5, targetEntityId: 20, CancellationToken.None);
        var events = new PlayerEventRepository(test.ConnectionString);
        var phase = new MovementAndFuelPhase(
            navRepo: nav,
            eventsRepo: events,
            codec: Codec,
            worldRepo: world);
        await phase.ExecuteAsync(new TurnTickContext(1), CancellationToken.None);

        var arrived = await world.GetEntityWithSlotsAsync(10);
        Assert.NotNull(arrived);
        Assert.Equal(5, arrived!.X);
        Assert.Equal(0, arrived.Y);
        Assert.True(LandedStateJson.TryRead(arrived.State, out var landedId));
        Assert.Equal(20, landedId);
        Assert.True(AnchorStateJson.TryRead(arrived.State, out var anchor));
        Assert.Equal(20, anchor!.EntityId);
        Assert.Equal(0, anchor.Dx);
        Assert.Equal(0, anchor.Dy);
        var module = await world.GetEntityWithSlotsAsync(30);
        Assert.Equal(5, module!.X);
        Assert.Equal(0, module.Y);
        Assert.Equal("idle", (await nav.GetFullStatusAsync(10, CancellationToken.None))!.Mode);

        // Тот же заход к планете, но топливо кончилось: автопосадки нет.
        nav = new NavigationRepository(test.ConnectionString);
        await nav.SetCourseAsync(11, 5, 0, 5, targetEntityId: 20, CancellationToken.None);
        var emptyPhase = new MovementAndFuelPhase(
            navRepo: nav,
            fuelBurners: [new NoFuelBurner()],
            codec: Codec,
            worldRepo: world);
        await emptyPhase.ExecuteAsync(new TurnTickContext(2), CancellationToken.None);
        var stopped = await world.GetEntityWithSlotsAsync(11);
        Assert.NotNull(stopped);
        Assert.False(LandedStateJson.TryRead(stopped!.State, out _));
        Assert.Equal("idle", (await nav.GetFullStatusAsync(11, CancellationToken.None))!.Mode);
    }

    [Fact]
    public async Task Planet_status_service_reports_space_orbit_and_landed_in_batch()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(11, EntityTemplates.PlayerShip, 1000, 0, controller: 1001),
            Entity(20, EntityTemplates.Planet, 5, 0, controller: null, name: "Луна-4"),
        ]);

        var near = await world.GetEntityWithSlotsAsync(10);
        var far = await world.GetEntityWithSlotsAsync(11);
        var map = await new PlanetStatusService().ResolveBatchAsync(
            world, [near!, far!], CancellationToken.None);
        Assert.Equal("orbit", map[10].Status);
        Assert.Equal(20, map[10].PlanetId);
        Assert.Equal("Луна-4", map[10].PlanetName);
        Assert.Equal("space", map[11].Status);
        Assert.Null(map[11].PlanetId);

        var nav = new NavigationRepository(test.ConnectionString);
        var service = new PlanetLandingService(world, nav, new EntityCommandGate(), null, null, Codec);
        Assert.Equal(200, (await service.LandAsync(10, 1001, "status-land", CancellationToken.None)).StatusCode);
        var landed = await world.GetEntityWithSlotsAsync(10);
        var landedInfo = await new PlanetStatusService().ResolveAsync(world, landed!, CancellationToken.None);
        Assert.Equal("landed", landedInfo.Status);
        Assert.Equal(20, landedInfo.PlanetId);
        Assert.Equal("Луна-4", landedInfo.PlanetName);
    }

    [Fact]
    public void New_navigation_and_radar_fields_serialize_without_raw_coordinates()
    {
        var observer = new PolarObserverDto
        {
            EntityId = "10",
            CurrentGlyph = "⟨g⟩",
            CourseMode = "idle",
            RemainingDistance = "0",
            Antenna = new PolarAntennaDto { Mode = "silence" },
            TargetBearingDeg = 34.125,
            TargetDistance = 1420.5,
            RemainingSeconds = 284,
            PlanetStatus = "landed",
            PlanetId = "20",
            PlanetName = "Луна-5",
        };
        var observerJson = JsonSerializer.SerializeToElement(observer, Json);
        Assert.Equal(34.125, observerJson.GetProperty("targetBearingDeg").GetDouble());
        Assert.Equal(1420.5, observerJson.GetProperty("targetDistance").GetDouble());
        Assert.Equal(284, observerJson.GetProperty("remainingSeconds").GetInt64());
        Assert.Equal("landed", observerJson.GetProperty("planetStatus").GetString());
        Assert.Equal("20", observerJson.GetProperty("planetId").GetString());
        Assert.Equal("Луна-5", observerJson.GetProperty("planetName").GetString());
        AssertNoRawCoordinates(observerJson);

        var nav = new NavigationStatusResponse
        {
            ShipEntityId = new EntityId(10),
            CurrentGlyph = "⟨g⟩",
            RemainingDistance = new QuantumMass(UInt128.Zero),
            PlanetStatus = "orbit",
            PlanetId = "20",
            PlanetName = "Луна-5",
        };
        var navJson = JsonSerializer.SerializeToElement(nav, Json);
        Assert.Equal("orbit", navJson.GetProperty("planetStatus").GetString());
        Assert.Equal("20", navJson.GetProperty("planetId").GetString());
        Assert.Equal("Луна-5", navJson.GetProperty("planetName").GetString());
        AssertNoRawCoordinates(navJson);

        var obj = new OwnedObjectDto
        {
            Id = "10",
            PlanetStatus = "landed",
            PlanetId = "20",
            PlanetName = "Луна-5",
        };
        var objectJson = JsonSerializer.SerializeToElement(obj, Json);
        Assert.Equal("landed", objectJson.GetProperty("planetStatus").GetString());
        Assert.Equal("20", objectJson.GetProperty("planetId").GetString());
        Assert.Equal("Луна-5", objectJson.GetProperty("planetName").GetString());
        AssertNoRawCoordinates(objectJson);
    }

    private sealed class NoFuelBurner : IFlightFuelBurner
    {
        public Task<bool> TryBurnForFlightAsync(long shipId, long currentTurn, CancellationToken ct = default) =>
            Task.FromResult(false);
    }

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller,
        string slots = "{}",
        string? name = null,
        long? parent = null,
        string state = "{}",
        IReadOnlyList<string>? properties = null) => new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = name ?? $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = slots,
            State = state,
            ParentEntityId = parent,
            ControllerPlayerId = controller,
            Properties = properties ?? [],
        };

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-planet-landing-" + Guid.NewGuid().ToString("N") + ".json");

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;

    private static JsonElement ValueJson(IResult result)
    {
        var value = Assert.IsAssignableFrom<IValueHttpResult>(result).Value;
        var json = JsonSerializer.Serialize(value, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static void AssertNoRawCoordinates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert.False(
                    ForbiddenCoordinateFields.Contains(property.Name),
                    $"Raw coordinate field leaked: {property.Name}");
                AssertNoRawCoordinates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                AssertNoRawCoordinates(item);
        }
    }
}
