using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;

namespace Izotope.Core.Tests;

public sealed class PolarRadarMotionTests
{
    private static readonly GlyphCodec Codec = new("polar-motion-test-secret");
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private static readonly HashSet<string> Forbidden = new(StringComparer.OrdinalIgnoreCase)
    {
        "x", "y", "originX", "originY", "currentX", "currentY", "targetX", "targetY",
    };
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public async Task Orbiting_planet_exposes_rates_orbit_and_stable_entity_glyph_without_coordinates()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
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
            Row(10, EntityTemplates.PlayerShip, -100, 0, controller: 1001),
            Row(100, EntityTemplates.Star, 0, 0),
            Row(101, EntityTemplates.Planet, 100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
        ]);
        await discovery.UpsertAsync(1001, 101, EntityTemplates.Planet,
            Codec.EncodeStable(100, 0), 100, 0, DateTimeOffset.UtcNow, CancellationToken.None);
        await antenna.SetWithUtcAsync(10, "receive", 0, null);

        var tick = await turns.BeginTickAsync(3600);
        var phase = new OrbitalMotionPhase(world, turns, null, Codec);
        await phase.ExecuteAsync(new TurnTickContext(tick.Turn)
        {
            DtSeconds = 3600,
            SimSeconds = tick.SimSeconds,
        });
        await turns.CompleteTickAsync(tick.Turn);
        var expected = OrbitMath.Position(0, 0, orbit, 3600);
        Assert.Equal(0, expected.X);
        Assert.Equal(100, expected.Y);

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var before = DateTimeOffset.UtcNow;
        var result = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turns,
            new RadarOptions(), new RadarTimingOptions { TickIntervalSeconds = 1 },
            Codec, null, discovery);
        var after = DateTimeOffset.UtcNow;

        var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        var planet = Assert.Single(snapshot.Contacts, c => c.EntityId == "101");
        Assert.Equal("charted", planet.Source);
        Assert.Equal(Codec.EncodeEntity(101), planet.Glyph);
        Assert.Equal(100, planet.OrbitRadius);
        Assert.Equal(14400, planet.OrbitPeriodSeconds);
        Assert.NotNull(planet.BearingRateMicroDegPerSec);
        Assert.True(planet.BearingRateMicroDegPerSec > 0, $"bearingRate={planet.BearingRateMicroDegPerSec}");
        Assert.NotNull(planet.DistanceRateMicroUnitsPerSec);
        Assert.True(planet.DistanceRateMicroUnitsPerSec < 0, $"distanceRate={planet.DistanceRateMicroUnitsPerSec}");
        Assert.NotNull(planet.MotionValidUntilUtc);
        var validitySeconds = (planet.MotionValidUntilUtc!.Value - snapshot.ServerUtc).TotalSeconds;
        Assert.InRange(validitySeconds, 3599, 3601);
        Assert.True(snapshot.ServerUtc >= before.AddSeconds(-1) && snapshot.ServerUtc <= after.AddSeconds(1));

        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot, Json));

        // Карточка цели отдаёт те же справочные поля движения без сырых координат.
        var cardResult = await RadarContactEndpoint.HandleAsync(
            http, "101", null, world, discovery, nav, new RadarOptions(), Codec,
            turnRepo: turns);
        Assert.Equal(200, StatusOf(cardResult));
        var card = Assert.IsType<RadarContactDetailsDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(cardResult).Value);
        Assert.Equal(Codec.EncodeEntity(101), card.Glyph);
        Assert.Equal(planet.BearingRateMicroDegPerSec, card.BearingRateMicroDegPerSec);
        Assert.Equal(planet.DistanceRateMicroUnitsPerSec, card.DistanceRateMicroUnitsPerSec);
        Assert.Equal(100, card.OrbitRadius);
        Assert.Equal(14400, card.OrbitPeriodSeconds);
        Assert.NotNull(card.ObservedAtUtc);
        Assert.NotNull(card.MotionValidUntilUtc);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(card, Json));
    }

    [Fact]
    public async Task Moving_observer_changes_relative_rates_of_static_charted_target()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Row(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Row(40, EntityTemplates.RockyPlanet, 1000, 0),
        ]);
        await discovery.UpsertAsync(1001, 40, EntityTemplates.RockyPlanet,
            Codec.EncodeStable(1000, 0), 1000, 0, DateTimeOffset.UtcNow, CancellationToken.None);
        // Корабль летит на юг (90°) со скоростью 3600 ед./ч = 1 ед./с.
        await nav.SetHeadingCourseAsync(10, 90, 10, 3600);
        await antenna.SetWithUtcAsync(10, "silence", 0, null);

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var result = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turns,
            new RadarOptions(), new RadarTimingOptions { TickIntervalSeconds = 1 },
            Codec, null, discovery);
        var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        var planet = Assert.Single(snapshot.Contacts, c => c.EntityId == "40");
        Assert.Equal(Codec.EncodeEntity(40), planet.Glyph);
        Assert.Null(planet.OrbitRadius);
        Assert.NotNull(planet.BearingRateMicroDegPerSec);
        Assert.InRange(planet.BearingRateMicroDegPerSec!.Value, -60_000, -55_000);
        Assert.NotNull(planet.DistanceRateMicroUnitsPerSec);
        Assert.InRange(Math.Abs(planet.DistanceRateMicroUnitsPerSec!.Value), 0, 5);
        Assert.NotNull(planet.MotionValidUntilUtc);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot, Json));
    }

    [Fact]
    public async Task Own_ship_in_transit_gets_relative_motion_rates()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Row(10, EntityTemplates.PlayerShip, -100, 0, controller: 1001),
            Row(11, EntityTemplates.Ship, 0, 100, controller: 1001),
        ]);
        await nav.SetHeadingCourseAsync(11, 90, 10, 3600);
        await antenna.SetWithUtcAsync(10, "receive", 0, null);

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var result = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turns,
            new RadarOptions(), new RadarTimingOptions { TickIntervalSeconds = 1 },
            Codec, null, discovery);
        var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        var ship = Assert.Single(snapshot.Contacts, c => c.EntityId == "11");
        Assert.Equal("own", ship.Source);
        Assert.True(ship.InTransit);
        Assert.Equal(Codec.EncodeEntity(11), ship.Glyph);
        Assert.NotNull(ship.BearingRateMicroDegPerSec);
        Assert.True(ship.BearingRateMicroDegPerSec > 0, $"bearingRate={ship.BearingRateMicroDegPerSec}");
        Assert.NotNull(ship.DistanceRateMicroUnitsPerSec);
        Assert.True(ship.DistanceRateMicroUnitsPerSec > 0, $"distanceRate={ship.DistanceRateMicroUnitsPerSec}");
        Assert.NotNull(ship.MotionValidUntilUtc);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot, Json));
    }

    [Fact]
    public async Task Anchored_base_inherits_velocity_of_orbiting_planet()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var turns = new TurnStateRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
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
            Row(10, EntityTemplates.PlayerShip, -100, 0, controller: 1001),
            Row(100, EntityTemplates.Star, 0, 0),
            Row(101, EntityTemplates.Planet, 100, 0, parent: 100,
                state: OrbitStateJson.WithOrbit("{}", orbit)),
            Row(102, EntityTemplates.Base, 105, 0, parent: 101,
                state: AnchorStateJson.WithAnchor("{}", new AnchorSpec(101, 5, 0))),
        ]);
        await discovery.UpsertAsync(1001, 101, EntityTemplates.Planet,
            Codec.EncodeStable(100, 0), 100, 0, DateTimeOffset.UtcNow, CancellationToken.None);
        await discovery.UpsertAsync(1001, 102, EntityTemplates.Base,
            Codec.EncodeStable(105, 0), 105, 0, DateTimeOffset.UtcNow, CancellationToken.None);
        await antenna.SetWithUtcAsync(10, "receive", 0, null);

        var tick = await turns.BeginTickAsync(3600);
        var phase = new OrbitalMotionPhase(world, turns, null, Codec);
        await phase.ExecuteAsync(new TurnTickContext(tick.Turn)
        {
            DtSeconds = 3600,
            SimSeconds = tick.SimSeconds,
        });
        await turns.CompleteTickAsync(tick.Turn);

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var result = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turns,
            new RadarOptions(), new RadarTimingOptions { TickIntervalSeconds = 1 },
            Codec, null, discovery);
        var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        var baseContact = Assert.Single(snapshot.Contacts, c => c.EntityId == "102");
        Assert.Equal(Codec.EncodeEntity(102), baseContact.Glyph);
        Assert.NotNull(baseContact.MotionValidUntilUtc);
        Assert.NotNull(baseContact.BearingRateMicroDegPerSec);
        Assert.True(baseContact.BearingRateMicroDegPerSec > 0, $"bearingRate={baseContact.BearingRateMicroDegPerSec}");
        Assert.NotNull(baseContact.DistanceRateMicroUnitsPerSec);
        Assert.True(baseContact.DistanceRateMicroUnitsPerSec < 0, $"distanceRate={baseContact.DistanceRateMicroUnitsPerSec}");
        Assert.Null(baseContact.OrbitRadius);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot, Json));
    }

    private static int StatusOf(IResult result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 0 : 0;

    private static void AssertNoRawCoordinates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert.DoesNotContain(property.Name, Forbidden);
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
        long? controller = null,
        string state = "{}") => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = $"{template} {id}",
        X = x,
        Y = y,
        ParentEntityId = parent,
        ControllerPlayerId = controller,
        State = state,
    };
}
