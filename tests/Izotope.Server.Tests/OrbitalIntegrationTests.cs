using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Antenna;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace Izotope.Server.Tests;

/// <summary>RT-18: realtime-шаг орбит 60 с, автосопровождение цели и orbit/simSeconds в DTO.</summary>
public sealed class OrbitalIntegrationTests
{
    private static readonly GlyphCodec Codec = new("orbital-integration-test-secret");

    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    private static readonly HashSet<string> ForbiddenCoordinateFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "x", "y", "originX", "originY", "currentX", "currentY", "targetX", "targetY",
    };

    [Fact]
    public async Task Realtime_60s_orbit_step_moves_planet_unmounted_module_and_signals_without_drift()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discoveries = new PlayerDiscoveryRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var grid = new SpatialGrid();
        var buffer = new RealtimeBuffer();
        var orbit = new OrbitSpec
        {
            StarId = 100,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        await world.BulkInsertAsync(
        [
            Row(100, EntityTemplates.Star, 1000, 0),
            Row(101, EntityTemplates.RockyPlanet, 1100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
            Row(102, EntityTemplates.ShipModule, 1105, 0,
                state: AnchorStateJson.WithAnchor("{}", new AnchorSpec(101, 5, 0))),
            Row(103, EntityTemplates.ShipModule, 1101, 0, parent: 101,
                state: AnchorStateJson.WithAnchor("{}", new AnchorSpec(101, 1, 0))),
        ]);
        Assert.True(await discoveries.RecordIfStaticAsync(
            1001, 101, EntityTemplates.RockyPlanet, 1100, 0, Codec.EncodeStable(1100, 0)));

        var options = new SimulationOptions { SimulationMode = "realtime", OrbitStepSeconds = 60 };
        var phase = new OrbitalMotionPhase(world, turns, grid, Codec, options, nav);

        var first = await turns.BeginTickAsync(59);
        Assert.False(first.Resumed);
        await phase.ExecuteAsync(new TurnTickContext(first.Turn)
        {
            DtSeconds = 59,
            SimSeconds = first.SimSeconds,
            Realtime = buffer,
        });
        var early = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal((1100L, 0L), (early!.X, early.Y));
        Assert.Equal(0, await turns.GetOrbitLastStepSecondsAsync());
        Assert.Empty(buffer.Drain());
        await turns.CompleteTickAsync(first.Turn);

        var second = await turns.BeginTickAsync(1);
        Assert.Equal(60, second.SimSeconds);
        var ctx = new TurnTickContext(second.Turn)
        {
            DtSeconds = 1,
            SimSeconds = second.SimSeconds,
            Realtime = buffer,
        };
        await phase.ExecuteAsync(ctx);

        var expected = OrbitMath.PositionAtSeconds(1000, 0, orbit, 60);
        Assert.NotEqual((1100L, 0L), expected);
        var planet = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal(expected.X, planet!.X);
        Assert.Equal(expected.Y, planet.Y);
        var unmounted = await world.GetEntityWithSlotsAsync(102);
        Assert.Equal(expected.X + 5, unmounted!.X);
        Assert.Equal(expected.Y, unmounted.Y);
        var mounted = await world.GetEntityWithSlotsAsync(103);
        Assert.Equal((1101L, 0L), (mounted!.X, mounted.Y));
        Assert.Equal(60, await turns.GetOrbitLastStepSecondsAsync());

        var discovered = await discoveries.GetAsync(1001, 101);
        Assert.NotNull(discovered);
        Assert.Equal(expected.X, discovered!.TargetX);
        Assert.Equal(expected.Y, discovered.TargetY);
        Assert.Equal(Codec.EncodeStable(expected.X, expected.Y), discovered.TargetGlyph);

        var events = buffer.Drain();
        var orbitEvent = Assert.Single(events);
        Assert.Equal(RealtimeStreams.WorldClock, orbitEvent.Stream);
        Assert.Equal(RealtimeEventTypes.WorldOrbitsUpdated, orbitEvent.Type);
        var payload = Assert.IsType<WorldOrbitsUpdatedPayload>(orbitEvent.Payload);
        Assert.Equal(60, payload.SimSeconds);
        Assert.True(payload.MovedCount >= 2);
        using (var doc = JsonDocument.Parse(JsonSerializer.Serialize(payload)))
        {
            var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
            Assert.Equal(["movedCount", "simSeconds"], keys);
        }

        // Повтор того же шага идемпотентен: ни сдвига, ни нового события.
        await phase.ExecuteAsync(ctx);
        var again = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal((expected.X, expected.Y), (again!.X, again.Y));
        Assert.Empty(buffer.Drain());
        await turns.CompleteTickAsync(second.Turn);

        // 61..119 с остаются на шаге 60, 120 с — шаг 120 от абсолютного времени.
        var third = await turns.BeginTickAsync(59);
        Assert.Equal(119, third.SimSeconds);
        await phase.ExecuteAsync(new TurnTickContext(third.Turn)
        {
            DtSeconds = 59,
            SimSeconds = third.SimSeconds,
            Realtime = buffer,
        });
        var held = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal((expected.X, expected.Y), (held!.X, held.Y));
        Assert.Equal(60, await turns.GetOrbitLastStepSecondsAsync());
        Assert.Empty(buffer.Drain());
        await turns.CompleteTickAsync(third.Turn);

        var fourth = await turns.BeginTickAsync(1);
        Assert.Equal(120, fourth.SimSeconds);
        await phase.ExecuteAsync(new TurnTickContext(fourth.Turn)
        {
            DtSeconds = 1,
            SimSeconds = fourth.SimSeconds,
            Realtime = buffer,
        });
        var expected2 = OrbitMath.PositionAtSeconds(1000, 0, orbit, 120);
        var moved = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal(expected2.X, moved!.X);
        Assert.Equal(expected2.Y, moved.Y);
        Assert.Equal(120, await turns.GetOrbitLastStepSecondsAsync());
        await turns.CompleteTickAsync(fourth.Turn);
    }

    [Fact]
    public async Task Course_with_target_entity_id_follows_planet_and_clears_anchor()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var orbit = new OrbitSpec
        {
            StarId = 100,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        await world.BulkInsertAsync(
        [
            Row(100, EntityTemplates.Star, 1000, 0),
            Row(101, EntityTemplates.RockyPlanet, 1100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
            Row(10, EntityTemplates.PlayerShip, 0, 0),
            Row(11, EntityTemplates.PlayerShip, 0, 500),
        ]);
        await world.SetAnchorAsync(10, new AnchorSpec(101, -50, 0), CancellationToken.None);
        await nav.SetCourseAsync(10, 1100, 0, 10, 101);
        await nav.SetCourseAsync(11, 5000, 500, 10);

        var own = await world.GetEntityWithSlotsAsync(10);
        Assert.NotNull(own);
        Assert.False(AnchorStateJson.TryRead(own!.State, out _));
        var status = await nav.GetFullStatusAsync(10);
        Assert.NotNull(status);
        Assert.Equal(101, status!.TargetEntityId);
        Assert.Equal("target", status.Mode);
        Assert.Equal(1100, status.TargetX);

        var options = new SimulationOptions { SimulationMode = "realtime", OrbitStepSeconds = 60 };
        var phase = new OrbitalMotionPhase(world, turns, null, null, options, nav);
        var tick = await turns.BeginTickAsync(60);
        await phase.ExecuteAsync(new TurnTickContext(tick.Turn)
        {
            DtSeconds = 60,
            SimSeconds = tick.SimSeconds,
        });

        var expected = OrbitMath.PositionAtSeconds(1000, 0, orbit, 60);
        var planet = await world.GetEntityWithSlotsAsync(101);
        Assert.Equal((expected.X, expected.Y), (planet!.X, planet.Y));
        var followed = await nav.GetFullStatusAsync(10);
        Assert.NotNull(followed);
        Assert.Equal(101, followed!.TargetEntityId);
        Assert.Equal(expected.X, followed.TargetX);
        Assert.Equal(expected.Y, followed.TargetY);
        Assert.True(followed.RemainingSeconds > 0);

        var fixedCourse = await nav.GetFullStatusAsync(11);
        Assert.NotNull(fixedCourse);
        Assert.Null(fixedCourse!.TargetEntityId);
        Assert.Equal(5000, fixedCourse.TargetX);
        Assert.Equal(500, fixedCourse.TargetY);
        await turns.CompleteTickAsync(tick.Turn);
    }

    [Fact]
    public async Task Polar_radar_contact_and_discoveries_expose_orbit_sim_seconds_and_target_without_coordinates()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var discoveries = new PlayerDiscoveryRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        var orbit = new OrbitSpec
        {
            StarId = 100,
            Radius = 100,
            PeriodTurns = 4,
            PhasePermille = 0,
            EpochTurn = 0,
        };
        await world.BulkInsertAsync(
        [
            Row(100, EntityTemplates.Star, 1000, 0, name: "Звезда-100"),
            Row(101, EntityTemplates.RockyPlanet, 1100, 0, parent: 100, name: "Планета-101",
                state: OrbitStateJson.WithOrbit("{}", orbit)),
            Row(10, EntityTemplates.PlayerShip, 0, 0, name: "Мой корабль", controller: 1001),
        ]);
        await discoveries.UpsertAsync(
            1001, 101, EntityTemplates.RockyPlanet, Codec.EncodeStable(1300, 200),
            1300, 200, DateTimeOffset.UtcNow.AddHours(-1), CancellationToken.None);
        await antenna.SetWithUtcAsync(10, "receive", 0, null);
        await nav.SetCourseAsync(10, 1100, 0, 5, 101);

        var tick = await turns.BeginTickAsync(60);
        await turns.CompleteTickAsync(tick.Turn);
        Assert.Equal(60, await turns.GetSimSecondsAsync());

        // Планета уже сдвинулась в world_entities, а запись открытия намеренно устарела:
        // API обязан брать живые координаты/глиф из world_entities.
        var expected = OrbitMath.PositionAtSeconds(1000, 0, orbit, 60);
        await ExecAsync(test.ConnectionString,
            $"UPDATE world_entities SET x = {expected.X}, y = {expected.Y} WHERE id = 101");

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var query = new RadarContactQuery(test.ConnectionString);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var options = new RadarOptions();
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };

        var radarResult = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turns,
            options, timing, Codec, null, discoveries);
        Assert.Equal(200, StatusOf(radarResult));
        var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(radarResult).Value);
        Assert.Equal(60, snapshot.SimSeconds);
        Assert.Equal("101", snapshot.Observer.TargetEntityId);
        Assert.Equal("Планета-101", snapshot.Observer.TargetName);
        var contact = Assert.Single(snapshot.Contacts, item => item.EntityId == "101");
        Assert.Equal("charted", contact.Source);
        Assert.Equal(Codec.EncodeStable(expected.X, expected.Y), contact.Glyph);
        Assert.NotNull(contact.Orbit);
        Assert.Equal("100", contact.Orbit!.StarEntityId);
        Assert.Equal(100, contact.Orbit.Radius);
        Assert.Equal(4, contact.Orbit.PeriodHours);
        Assert.Equal(0, contact.Orbit.PhasePermille);
        Assert.Equal(0, contact.Orbit.EpochTurn);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

        var cardResult = await RadarContactEndpoint.HandleAsync(
            http, "101", null, world, discoveries, nav, options, Codec);
        Assert.Equal(200, StatusOf(cardResult));
        var card = Assert.IsType<RadarContactDetailsDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(cardResult).Value);
        Assert.Equal(Codec.EncodeStable(expected.X, expected.Y), card.Glyph);
        Assert.NotNull(card.Orbit);
        Assert.Equal(100, card.Orbit!.Radius);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(card,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

        var discoveriesResult = await RadarDiscoveriesEndpoint.HandleAsync(
            http, null, world, discoveries, nav, Codec, CancellationToken.None);
        Assert.Equal(200, StatusOf(discoveriesResult));
        var list = Assert.IsType<RadarDiscoveriesDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(discoveriesResult).Value);
        var item = Assert.Single(list.Discoveries);
        Assert.Equal("101", item.EntityId);
        Assert.Equal(Codec.EncodeStable(expected.X, expected.Y), item.Glyph);
        Assert.NotNull(item.Orbit);
        Assert.Equal(4, item.Orbit!.PeriodHours);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(list,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }

    private static int StatusOf(IResult result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;

    private static void AssertNoRawCoordinates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert.DoesNotContain(property.Name, ForbiddenCoordinateFields);
                AssertNoRawCoordinates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                AssertNoRawCoordinates(item);
        }
    }

    private static WorldEntityRecord Row(
        long id,
        string template,
        long x,
        long y,
        long? parent = null,
        string state = "{}",
        string? name = null,
        long? controller = null) => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = name ?? $"{template} {id}",
        X = x,
        Y = y,
        ParentEntityId = parent,
        State = state,
        ControllerPlayerId = controller,
    };

    private static async Task ExecAsync(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
