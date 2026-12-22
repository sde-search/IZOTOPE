using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Antenna;
using Izotope.Server.Features.Glyphs;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Scan;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class PolarRadarTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly HashSet<string> ForbiddenCoordinateFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "x", "y", "originX", "originY", "currentX", "currentY", "targetX", "targetY",
    };

    private static readonly GlyphCodec Codec = new("polar-radar-test-secret");

    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Theory]
    [InlineData(100, 0, 0, 100)]
    [InlineData(0, 100, 90, 100)]
    [InlineData(-100, 0, 180, 100)]
    [InlineData(0, -100, 270, 100)]
    [InlineData(3, 4, 53.13, 5)]
    public void PolarProjection_cardinal_angles_and_distance(
        int targetX,
        int targetY,
        double bearing,
        double distance)
    {
        var (actualBearing, actualDistance) = PolarProjection.Compute(0, 0, targetX, targetY);
        Assert.Equal(bearing, actualBearing, 3);
        Assert.Equal(distance, actualDistance, 3);
    }

    [Fact]
    public void PolarProjection_zero_offset_is_zero_bearing_and_zero_distance()
    {
        var (bearing, distance) = PolarProjection.Compute(10, 20, 10, 20);
        Assert.Equal(0.0, bearing);
        Assert.Equal(0.0, distance);
    }

    [Fact]
    public void PolarProjection_bearing_keeps_three_decimal_precision()
    {
        var (bearing, distance) = PolarProjection.Compute(0, 0, 1000, 1);
        Assert.Equal(0.057, bearing);
        Assert.InRange(distance, Math.Sqrt(1000.0 * 1000.0 + 1.0) - 1e-9,
            Math.Sqrt(1000.0 * 1000.0 + 1.0) + 1e-9);
        var (exact, _) = PolarProjection.Compute(0, 0, 300, 400);
        Assert.Equal(53.13, exact);
    }

    [Fact]
    public void PolarProjection_matches_DirectionTable_and_WaveGeometry_for_all_degrees()
    {
        for (var deg = 0; deg < 360; deg++)
        {
            var (cos, sin) = DirectionTable.GetVector(deg);
            var targetX = cos;
            var targetY = sin;
            var (bearing, distance) = PolarProjection.Compute(0, 0, targetX, targetY);
            var diff = Math.Abs(((bearing - deg + 540.0) % 360.0) - 180.0);
            Assert.True(diff <= 0.1, $"deg={deg}, bearing={bearing}, diff={diff}");
            Assert.InRange(distance, 9999.0, 10001.0);

            Assert.Equal(deg, WaveGeometry.ApproximateBearingDeg(0, 0, targetX, targetY));
            Assert.True(WaveGeometry.IsInSector(
                0, 0, targetX, targetY, (deg + 355) % 360, (deg + 5) % 360));
        }
    }

    [Fact]
    public void PolarRadarSnapshot_and_radar_events_serialize_without_raw_coordinates()
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new PolarRadarSnapshotDto
        {
            ServerUtc = now,
            CurrentTurn = 5,
            NextTickUtc = now.AddSeconds(1),
            TickIntervalSeconds = 1,
            PassiveRadius = 15000,
            Observer = new PolarObserverDto
            {
                EntityId = "10",
                CurrentGlyph = Codec.EncodeStable(0, 0),
                InTransit = true,
                CourseMode = "heading",
                HeadingDeg = 90,
                Speed = 42,
                MaxSpeed = 42,
                RemainingDistance = "420",
                EstimatedArrivalUtc = now.AddHours(1),
                Antenna = new PolarAntennaDto
                {
                    Mode = "receive",
                    Online = true,
                    OfflineUntilTurn = 0,
                    Listening = true,
                    Exposed = false,
                },
            },
            Contacts =
            [
                new PolarContactDto
                {
                    Glyph = Codec.EncodeStable(100, 0),
                    BearingDeg = 0,
                    Distance = 100,
                    Explored = true,
                    Kind = "unknown",
                },
            ],
            Waves =
            [
                Wave(),
            ],
            Echoes =
            [
                Echo(now),
            ],
        };

        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot, Json));

        object[] events =
        [
            new WaveEmittedPayload
            {
                EntityId = "10",
                WaveId = 1,
                Kind = "scan_pulse",
                OriginGlyph = Codec.EncodeStable(0, 0),
                AngleStart = 0,
                AngleEnd = 360,
                SectorWidth = 360,
                Speed = 46,
                MaxRadius = 15000,
                CurrentRadius = 0,
                Turn = 5,
            },
            new EchoReceivedPayload
            {
                EntityId = "10",
                PlayerId = "1001",
                TargetEntityId = "20",
                Glyph = Codec.EncodeStable(100, 0),
                NewDiscovery = true,
                Turn = 5,
            },
            new PolarAlertPayload
            {
                EntityId = "10",
                BearingDeg = 90,
                OriginGlyph = Codec.EncodeStable(100, 0),
                DetectedAtUtc = now,
            },
            new CommsMessagePayload
            {
                EntityId = "10",
                BearingDeg = 45,
                SenderGlyph = Codec.EncodeStable(100, 0),
                Message = "Привет",
                ReceivedAtUtc = now,
                Turn = 5,
            },
            new PolarWavesSyncedPayload
            {
                EntityId = "10",
                ServerUtc = now,
                AnchorUtc = now,
                Waves = [Wave()],
            },
        ];

        foreach (var payload in events)
        {
            var envelope = new RealtimeEventEnvelope
            {
                Stream = "entity:10",
                Seq = 1,
                Turn = 5,
                ServerUtc = now,
                Type = RealtimeEventTypes.RadarAlertReceived,
                Payload = payload,
            };
            AssertNoRawCoordinates(JsonSerializer.SerializeToElement(envelope, Json));
        }
    }

    [Fact]
    public async Task PolarRadar_requires_authentication_and_reports_missing_postgres()
    {
        var anonymous = await PolarRadarEndpoint.HandleAsync(
            new DefaultHttpContext(), null, null, null, null, null, null, null, null, null,
            new RadarOptions(), new RadarTimingOptions(), Codec, null);
        Assert.Equal(401, StatusOf(anonymous));

        var context = new DefaultHttpContext();
        context.Items["Player"] = Player;
        var unavailable = await PolarRadarEndpoint.HandleAsync(
            context, null, null, null, null, null, null, null, null, null,
            new RadarOptions(), new RadarTimingOptions(), Codec, null);
        Assert.Equal(503, StatusOf(unavailable));
    }

    [Fact]
    public async Task PolarRadar_visibility_access_401_403_and_optional_entity_ids()
    {
        // Legacy requests without entityId still deserialize (entityId optional).
        var antennaLegacy = JsonSerializer.Deserialize<AntennaModeRequest>(
            "{\"mode\":\"receive\"}", Json);
        Assert.NotNull(antennaLegacy);
        Assert.Null(antennaLegacy!.EntityId);
        Assert.Equal("receive", antennaLegacy.Mode);

        var pulseLegacy = JsonSerializer.Deserialize<PulseRequest>(
            "{\"angleStart\":0,\"angleEnd\":360}", Json);
        Assert.NotNull(pulseLegacy);
        Assert.Null(pulseLegacy!.EntityId);
        Assert.Equal(360, pulseLegacy.AngleEnd);

        var pulseWithEntity = JsonSerializer.Deserialize<PulseRequest>(
            "{\"angleStart\":10,\"angleEnd\":20,\"entityId\":\"20\"}", Json);
        Assert.Equal("20", pulseWithEntity!.EntityId);

        var courseLegacy = JsonSerializer.Deserialize<GlyphCourseRequest>(
            "{\"glyph\":\"⟨x⟩\"}", Json);
        Assert.Null(courseLegacy!.EntityId);
        var headingWithEntity = JsonSerializer.Deserialize<HeadingCourseRequest>(
            "{\"headingDeg\":90,\"hours\":3,\"entityId\":\"20\"}", Json);
        Assert.Equal("20", headingWithEntity!.EntityId);

        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(20, EntityTemplates.PlayerShip, 100, 0, controller: 1002),
            Entity(30, EntityTemplates.Base, 50, 0, controller: 1001),
        ]);

        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "silence", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var ownWaveId = await waves.CreateWaveAsync(WaveRecord(10, 0, 0));
        var foreignWaveId = await waves.CreateWaveAsync(WaveRecord(20, 100, 0));
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var now = DateTimeOffset.UtcNow;
        await echoes.AddAsync(new RadarEchoRecord
        {
            ObserverEntityId = 10,
            ObserverPlayerId = 1001,
            WaveId = ownWaveId,
            TargetEntityId = 30,
            TargetGlyph = Codec.EncodeStable(200, 0),
            TargetX = 200,
            TargetY = 0,
            SignatureClass = "Star",
            SignalStrengthPermille = 750,
            DetectedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(10),
        });

        var options = new RadarOptions { PassiveRadius = 15000, MaxContacts = 24, CandidateCap = 2000 };
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var query = new RadarContactQuery(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var turnRepo = new TurnStateRepository(test.ConnectionString);

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;

        // Listening=false: только свои объекты (Base 30), чужие корабли скрыты; волны и эхо свои.
        var silentResult = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null);
        var silent = Snapshot(silentResult);
        var silentOwn = Assert.Single(silent.Contacts);
        Assert.Equal("30", silentOwn.EntityId);
        Assert.Equal("own", silentOwn.Source);
        var silentWave = Assert.Single(silent.Waves);
        Assert.Equal(ownWaveId, silentWave.WaveId);
        Assert.True(silentWave.IsOwn);
        Assert.DoesNotContain(silent.Waves, wave => wave.WaveId == foreignWaveId);
        Assert.Single(silent.Echoes);
        Assert.Equal(0.75, silent.Echoes[0].SignalStrength, 3);

        // Listening=true: свои + пассивный контакт вплотную (чужой корабль на 100 ед. <= NearPassiveRadius 300).
        await antenna.SetWithUtcAsync(10, "receive", 0, null);
        var listening = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null));
        Assert.Equal(2, listening.Contacts.Count);
        Assert.Contains(listening.Contacts, c => c.EntityId == "30" && c.Source == "own");
        Assert.Contains(listening.Contacts, c => c.EntityId == "20" && c.Source == "passive");
        Assert.Equal(300, listening.Scanner.NearPassiveRadius);
        Assert.Equal(1000, listening.Scanner.BaseRange360);
        Assert.Equal(36000, listening.Scanner.MaxBeamRange);
        Assert.Equal(10, listening.Scanner.MinSectorDeg);
        Assert.Equal(100, listening.Scanner.ScannerPowerPercent);
        Assert.Equal(100, listening.Scanner.PulseFuelCost);
        Assert.Contains(listening.Waves, wave => wave.WaveId == ownWaveId);
        Assert.Contains(listening.Waves, wave => wave.WaveId == foreignWaveId);
        Assert.All(listening.Waves, wave => Assert.NotNull(wave.OriginGlyph));

        // Foreign entityId -> 403; missing -> 404; own base -> 200 with that observer.
        Assert.Equal(403, StatusOf(await PolarRadarEndpoint.HandleAsync(
            http, "20", world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null)));
        Assert.Equal(404, StatusOf(await PolarRadarEndpoint.HandleAsync(
            http, "999", world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null)));
        var owned = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, "30", world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null));
        Assert.Equal("30", owned.Observer.EntityId);
        Assert.Equal(Codec.EncodeStable(50, 0), owned.Observer.CurrentGlyph);

        // Access check with foreign entity directly.
        var denied = OwnedEntityRules.ResolveAsync("20", Player, world, CancellationToken.None);
        var (_, error) = await denied;
        Assert.Equal(403, StatusOf(error));
    }

    [Fact]
    public async Task Strict_fog_of_war_hides_unscanned_body_and_persists_charted_contact_with_composition()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var node = new SlotNode
        {
            BlueprintId = "bp_planet_40",
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 600)),
                ["n2"] = new(new LedgerId(206), new UInt128(0, 400)),
            },
        };
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(40, EntityTemplates.RockyPlanet, 5000, 0, controller: null,
                slots: BlueprintSerializer.Serialize(node), name: "Планета-40",
                blueprintId: "bp_planet_40"),
            Entity(41, EntityTemplates.PlayerShip, 5000, 1000, controller: 1002),
        ]);

        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "receive", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var turnRepo = new TurnStateRepository(test.ConnectionString);
        var options = new RadarOptions();
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;

        // 1. Неразведанная планета на 5000 ед. отсутствует в контактах и закрыта в карточке (403).
        var before = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null, discovery));
        Assert.DoesNotContain(before.Contacts, c => c.EntityId == "40");
        Assert.DoesNotContain(before.Contacts, c => c.EntityId == "41");
        var denied = await RadarContactEndpoint.HandleAsync(
            http, "40", null, world, discovery, nav, options, Codec);
        Assert.Equal(403, StatusOf(denied));

        // 2. Возврат эха через фазу 300 закрепляет статическую планету, но не чужой корабль.
        var now = DateTimeOffset.UtcNow;
        await waves.AddPendingEchoAsync(new PendingEchoRecord
        {
            SenderPlayerId = 1001,
            SenderShipId = 10,
            TargetEntityId = 40,
            TargetX = 5000,
            TargetY = 0,
            TargetTemplate = EntityTemplates.RockyPlanet,
            HitTurn = 1,
            ArrivalTurn = 1,
            WaveId = 7,
            ArrivalUtc = now.AddSeconds(-1),
        });
        await waves.AddPendingEchoAsync(new PendingEchoRecord
        {
            SenderPlayerId = 1001,
            SenderShipId = 10,
            TargetEntityId = 41,
            TargetX = 5000,
            TargetY = 1000,
            TargetTemplate = EntityTemplates.PlayerShip,
            HitTurn = 1,
            ArrivalTurn = 1,
            WaveId = 7,
            ArrivalUtc = now.AddSeconds(-1),
        });
        var handler = new SignalWaveTickHandler(
            waves, query, antenna, null, null, Codec, echoes, timing, world, null, discovery);
        await handler.ProcessTickAsync(2, null, 1, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.NotNull(await discovery.GetAsync(1001, 40, CancellationToken.None));
        Assert.Null(await discovery.GetAsync(1001, 41, CancellationToken.None));
        Assert.False(await discovery.RecordIfStaticAsync(
            1001, 41, EntityTemplates.PlayerShip, 5000, 1000, Codec.EncodeStable(5000, 1000),
            CancellationToken.None));

        // 3. Даже с выключенной антенной charted-планета остаётся в контактах.
        await antenna.SetWithUtcAsync(10, "silence", 0, null);
        var after = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, null, discovery));
        var planet = Assert.Single(after.Contacts);
        Assert.Equal("40", planet.EntityId);
        Assert.Equal("charted", planet.Source);
        Assert.Equal(EntityTemplates.RockyPlanet, planet.Kind);
        Assert.Equal(Codec.EncodeStable(5000, 0), planet.Glyph);
        Assert.Equal(0, planet.BearingDeg, 3);
        Assert.Equal(5000, planet.Distance, 3);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(after, Json));

        // 4. Карточка открытой цели: 200, полный состав с долями, без x/y.
        var cardResult = await RadarContactEndpoint.HandleAsync(
            http, "40", null, world, discovery, nav, options, Codec);
        Assert.Equal(200, StatusOf(cardResult));
        var card = Assert.IsType<RadarContactDetailsDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(cardResult).Value);
        Assert.Equal("40", card.EntityId);
        Assert.Equal("Планета-40", card.Name);
        Assert.Equal("charted", card.Source);
        Assert.Equal(EntityTemplates.RockyPlanet, card.Kind);
        Assert.Equal("1000", card.TotalMass);
        Assert.Equal("bp_planet_40", card.BlueprintCode);
        Assert.True(card.Extractable);
        Assert.Equal([1, 2], card.Tiers);
        Assert.Equal(2, card.Composition.Count);
        var protium = Assert.Single(card.Composition, l => l.SubstanceId == "101");
        Assert.Equal(SubstanceNames.GetName(SubstanceLedgers.Protium), protium.Name);
        Assert.Equal("600", protium.Amount);
        Assert.Equal(600, protium.SharePermille);
        Assert.Equal(1, protium.Tier);
        var helios = Assert.Single(card.Composition, l => l.SubstanceId == "206");
        Assert.Equal("400", helios.Amount);
        Assert.Equal(400, helios.SharePermille);
        Assert.Equal(2, helios.Tier);
        Assert.NotNull(card.DiscoveredAtUtc);
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(card, Json));

        // 5. Свой объект — own/200; неизвестный id — 404; битый id — 400.
        var ownCard = await RadarContactEndpoint.HandleAsync(
            http, "10", null, world, discovery, nav, options, Codec);
        Assert.Equal(200, StatusOf(ownCard));
        Assert.Equal(404, StatusOf(await RadarContactEndpoint.HandleAsync(
            http, "999", null, world, discovery, nav, options, Codec)));
        Assert.Equal(400, StatusOf(await RadarContactEndpoint.HandleAsync(
            http, "abc", null, world, discovery, nav, options, Codec)));
    }

    [Fact]
    public async Task PolarRadar_observer_subUnitPermille_reflects_accumulator_and_is_zero_idle()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync([Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001)]);
        var nav = new NavigationRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "silence", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        var turnRepo = new TurnStateRepository(test.ConnectionString);
        var options = new RadarOptions();
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var stats = new ShipStatsProvider(world);
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var accumulators = new SimulationAccumulatorStore();
        accumulators.Update(10, state => state.DistRemainder = 1800);

        await nav.SetCourseAsync(10, 300, 400, 5, CancellationToken.None);
        var moving = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats, accumulators: accumulators));
        Assert.True(moving.Observer.InTransit);
        Assert.Equal(500, moving.Observer.SubUnitPermille);
        var json = JsonSerializer.SerializeToElement(moving, Json);
        AssertNoRawCoordinates(json);
        Assert.Equal(500, json.GetProperty("observer").GetProperty("subUnitPermille").GetInt32());

        accumulators.Update(10, state => state.DistRemainder = 999_999);
        var capped = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats, accumulators: accumulators));
        Assert.Equal(999, capped.Observer.SubUnitPermille);

        await nav.UpdateShipPositionAsync(10, 0, 0, arrived: true, CancellationToken.None);
        var idle = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats, accumulators: accumulators));
        Assert.False(idle.Observer.InTransit);
        Assert.Equal(0, idle.Observer.SubUnitPermille);
    }

    [Fact]
    public async Task PolarRadar_target_heading_eta_and_idle_speed_contract()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
        ]);

        var nav = new NavigationRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "silence", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        var turnRepo = new TurnStateRepository(test.ConnectionString);
        var stats = new ShipStatsProvider(world);
        var options = new RadarOptions();
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;

        // Цель (300, 400): пеленг ~53.13°, дистанция 500.
        await nav.SetCourseAsync(10, 300, 400, 5, CancellationToken.None);
        var before = DateTimeOffset.UtcNow;
        var moving = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats));
        Assert.True(moving.Observer.InTransit);
        Assert.Equal("target", moving.Observer.CourseMode);
        Assert.Equal(53, moving.Observer.HeadingDeg);
        Assert.Equal("500", moving.Observer.RemainingDistance);
        Assert.Equal(moving.Observer.MaxSpeed, moving.Observer.Speed);
        Assert.True(moving.Observer.MaxSpeed > 0);
        Assert.True(moving.Observer.TargetBearingDeg.HasValue);
        Assert.Equal(53.13, moving.Observer.TargetBearingDeg!.Value, 3);
        Assert.True(moving.Observer.TargetDistance.HasValue);
        Assert.Equal(500.0, moving.Observer.TargetDistance!.Value, 3);
        Assert.Equal("space", moving.Observer.PlanetStatus);
        Assert.NotNull(moving.Observer.EstimatedArrivalUtc);
        var expectedSeconds = Math.Ceiling(500.0 * 3600.0 / moving.Observer.MaxSpeed);
        Assert.Equal((long)expectedSeconds, moving.Observer.RemainingSeconds);
        var delta = (moving.Observer.EstimatedArrivalUtc!.Value - before).TotalSeconds;
        Assert.InRange(delta, expectedSeconds - 60, expectedSeconds + 60);
        Assert.True(delta > 3600); // часы, а не секунды/тики
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(moving, Json));

        // Стоянка: inTransit=false => текущая скорость 0 при maxSpeed > 0.
        await nav.UpdateShipPositionAsync(10, 0, 0, arrived: true, CancellationToken.None);
        var idle = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats));
        Assert.False(idle.Observer.InTransit);
        Assert.Equal("idle", idle.Observer.CourseMode);
        Assert.Equal(0, idle.Observer.Speed);
        Assert.True(idle.Observer.MaxSpeed > 0);
        Assert.Null(idle.Observer.HeadingDeg);
        Assert.Null(idle.Observer.EstimatedArrivalUtc);
        Assert.Null(idle.Observer.TargetBearingDeg);
        Assert.Null(idle.Observer.TargetDistance);
        Assert.Null(idle.Observer.RemainingSeconds);

        // Режим heading: остаток часов * 3600 секунд.
        await nav.SetHeadingCourseAsync(10, 90, 2, 5, CancellationToken.None);
        var heading = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats));
        Assert.Equal("heading", heading.Observer.CourseMode);
        Assert.Equal(90, heading.Observer.HeadingDeg);
        Assert.Equal(2 * heading.Observer.MaxSpeed, long.Parse(heading.Observer.RemainingDistance!));
        Assert.Equal(90.0, heading.Observer.TargetBearingDeg!.Value, 3);
        Assert.Equal(7200, heading.Observer.RemainingSeconds);
        Assert.Equal(2.0 * heading.Observer.MaxSpeed, heading.Observer.TargetDistance!.Value, 3);
        var headingDelta = (heading.Observer.EstimatedArrivalUtc!.Value - before).TotalSeconds;
        Assert.InRange(headingDelta, 7200 - 60, 7200 + 60);
    }

    [Fact]
    public async Task PolarRadar_is_drifting_false_for_idle_empty_tank_and_true_for_moving_empty_tank()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = Path.Combine(Path.GetTempPath(), "izotope-polar-drift-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var tank = properties.Add(
                "Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "1000" });
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}",
                    properties: [tank.Id]),
            ]);
            var ledger = test.Ledger;
            await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, SubstanceLedgers.Protium);
            await ledger.CreateAccountAsync(new EntityId(10), SubstanceLedgers.Protium);
            await ledger.TransferAsync(
                AccountId.From(SystemEntityIds.BigBang, SubstanceLedgers.Protium),
                AccountId.From(new EntityId(10), SubstanceLedgers.Protium),
                new QuantumMass((UInt128)100),
                ledger.NextTransferId());
            var nav = new NavigationRepository(test.ConnectionString);
            var antenna = new AntennaRepository(test.ConnectionString);
            await antenna.SetWithUtcAsync(10, "silence", 0, null);
            var waves = new SignalWaveRepository(test.ConnectionString);
            var echoes = new RadarEchoRepository(test.ConnectionString);
            var query = new RadarContactQuery(test.ConnectionString);
            var turnRepo = new TurnStateRepository(test.ConnectionString);
            var stats = new ShipStatsProvider(world, null, properties);
            var options = new RadarOptions();
            var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;

            // Стоянка с пустым баком — это не дрейф.
            var idle = Snapshot(await PolarRadarEndpoint.HandleAsync(
                http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
                options, timing, Codec, stats, ledger: ledger, propertyStore: properties));
            Assert.False(idle.Observer.InTransit);
            Assert.False(idle.Observer.IsDrifting);

            // В пути с пустым баком — дрейф.
            await nav.SetCourseAsync(10, 500, 0, 1, CancellationToken.None);
            var drifting = Snapshot(await PolarRadarEndpoint.HandleAsync(
                http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
                options, timing, Codec, stats, ledger: ledger, propertyStore: properties));
            Assert.True(drifting.Observer.InTransit);
            Assert.True(drifting.Observer.IsDrifting);

            // В пути с топливом — уже не дрейф.
            await world.UpdateMechanicStateAsync(10, "fuel.tank", "{\"v\":\"2\",\"fill\":\"100\"}", CancellationToken.None);
            var fueled = Snapshot(await PolarRadarEndpoint.HandleAsync(
                http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
                options, timing, Codec, stats, ledger: ledger, propertyStore: properties));
            Assert.True(fueled.Observer.InTransit);
            Assert.False(fueled.Observer.IsDrifting);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void PolarWave_mapper_exposes_realtime_speed_in_units_per_second_and_seconds_to_expiry()
    {
        var before = DateTimeOffset.UtcNow;
        var wave = new SignalWaveRecord
        {
            SenderShipId = 10,
            SenderPlayerId = 1001,
            Kind = "scan_pulse",
            OriginX = 0,
            OriginY = 0,
            AngleStart = 0,
            AngleEnd = 360,
            Speed = 300 * 3600,
            MaxRadius = 1300,
            CurrentRadius = 100,
            Payload = "",
            CreatedTurn = 0,
            EmittedAtUtc = before,
        };
        var dto = PolarRadarMapper.ToWaveDto(wave, 10, 0, 0, Codec, 1, before);
        Assert.Equal(300.0, dto.WaveSpeedUnitsPerSec, 6);
        Assert.Equal((1300 - 100) / 300.0, (dto.ExpiresAtUtc - before).TotalSeconds, 3);

        var hourly = SignalEndpoint.ResolveWaveSpeedPerHour(
            8, new RadarOptions { SimulationMode = "hourly" }, out var hourlySec);
        Assert.Equal(8, hourly);
        Assert.Equal(0, hourlySec);
        var realtime = SignalEndpoint.ResolveWaveSpeedPerHour(
            8,
            new RadarOptions
            {
                SimulationMode = "realtime",
                WaveRealtimeMinSpeedUnitsPerSec = 300,
                WaveRealtimeSpeedMultiplier = 8,
            },
            out var realtimeSec);
        Assert.Equal(300, realtimeSec);
        Assert.Equal(300L * 3600L, realtime);

        // 300 ед./с: 1000 ед. проходятся за 4 секунды.
        var (radius, rem) = WaveGeometry.AdvanceRadius(0, 5000, realtime, 4, 0);
        Assert.Equal(1200, radius);
        Assert.Equal(0, rem);
        Assert.True(radius >= 1000);
    }

    [Fact]
    public async Task Realtime_wave_reaches_1000_units_in_4_seconds_and_schedules_echo_in_real_seconds()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(40, EntityTemplates.RockyPlanet, 1000, 0, controller: null),
        ]);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "transmit", 0, null);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var waveId = await waves.CreateWaveAsync(new SignalWaveRecord
        {
            SenderShipId = 10,
            SenderPlayerId = 1001,
            Kind = "scan_pulse",
            OriginX = 0,
            OriginY = 0,
            AngleStart = 0,
            AngleEnd = 360,
            Speed = 300 * 3600,
            MaxRadius = 5000,
            CurrentRadius = 0,
            Payload = "",
            CreatedTurn = 1,
            EmittedAtUtc = DateTimeOffset.UtcNow,
            RadiusRemainder = 0,
        });
        var handler = new SignalWaveTickHandler(
            waves, query, antenna, null, null, Codec, echoes, timing, world, null, discovery);
        var now = DateTimeOffset.UtcNow;
        await handler.ProcessTickAsync(1, null, 4, now, CancellationToken.None);

        var active = await waves.GetActiveWavesAsync(CancellationToken.None);
        var wave = Assert.Single(active, w => w.Id == waveId);
        Assert.True(wave.CurrentRadius >= 1000);

        // Эхо от планеты на 1000 ед.: ceil(1000 * 3600 / 1_080_000) = 4 с.
        var notYet = await waves.PopArrivedEchoesAsync(1, now.AddSeconds(3), CancellationToken.None);
        Assert.Empty(notYet);
        var arrived = await waves.PopArrivedEchoesAsync(1, now.AddSeconds(4) + TimeSpan.FromMilliseconds(500), CancellationToken.None);
        var echo = Assert.Single(arrived, e => e.TargetEntityId == 40);
        Assert.Equal(waveId, echo.WaveId);
        Assert.NotNull(echo.ArrivalUtc);
        Assert.InRange((echo.ArrivalUtc!.Value - now).TotalSeconds, 3.5, 40.0);
        Assert.True((echo.ArrivalUtc!.Value - now).TotalSeconds < 60.0);
    }

    [Fact]
    public void Radar_contact_card_and_scanner_contracts_have_no_raw_coordinates()
    {
        var now = DateTimeOffset.UtcNow;
        var details = new RadarContactDetailsDto
        {
            EntityId = "40",
            Glyph = Codec.EncodeStable(5000, 0),
            Kind = EntityTemplates.RockyPlanet,
            Name = "Планета-40",
            Source = "charted",
            DiscoveredAtUtc = now,
            BearingDeg = 0,
            Distance = 5000,
            TotalMass = "1000",
            BlueprintCode = "bp_planet_40",
            Extractable = true,
            Tiers = [1, 2],
            Composition =
            [
                new RadarContactSubstanceDto
                {
                    SubstanceId = "101",
                    Name = SubstanceNames.GetName(SubstanceLedgers.Protium),
                    Tier = 1,
                    Amount = "600",
                    SharePermille = 600,
                },
            ],
            Properties = ["prop_x"],
        };
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(details, Json));

        var scanner = new PolarScannerDto();
        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(scanner, Json));

        var contact = new PolarContactDto
        {
            EntityId = "40",
            Glyph = Codec.EncodeStable(5000, 0),
            BearingDeg = 0,
            Distance = 5000,
            Explored = true,
            Kind = EntityTemplates.RockyPlanet,
            Source = "charted",
        };
        var contactJson = JsonSerializer.SerializeToElement(contact, Json);
        AssertNoRawCoordinates(contactJson);
        Assert.Equal("40", contactJson.GetProperty("entityId").GetString());
        Assert.Equal("charted", contactJson.GetProperty("source").GetString());

        var echo = Echo(now) with { EntityId = "40", Charted = true };
        var echoJson = JsonSerializer.SerializeToElement(echo, Json);
        AssertNoRawCoordinates(echoJson);
        Assert.Equal("40", echoJson.GetProperty("entityId").GetString());
        Assert.True(echoJson.GetProperty("charted").GetBoolean());
        Assert.Equal(JsonValueKind.Number, echoJson.GetProperty("bearingDeg").ValueKind);
        Assert.Equal(JsonValueKind.String, echoJson.GetProperty("expiresAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.String, echoJson.GetProperty("signatureClass").ValueKind);
    }

    private static PolarWaveDto Wave() => new()
    {
        WaveId = 1,
        Kind = "scan_pulse",
        IsOwn = true,
        OriginGlyph = Codec.EncodeStable(0, 0),
        OriginBearingDeg = 0,
        OriginDistance = 0,
        AngleStart = 0,
        AngleEnd = 360,
        CurrentRadius = 100,
        MaxRadius = 15000,
        SpeedPerTick = 46,
        WaveSpeedUnitsPerSec = 46,
        EmittedAtUtc = DateTimeOffset.UtcNow,
        AnchorUtc = DateTimeOffset.UtcNow,
        ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1),
    };

    private static PolarEchoDto Echo(DateTimeOffset now) => new()
    {
        EchoId = 1,
        WaveId = 1,
        Glyph = Codec.EncodeStable(100, 0),
        BearingDeg = 0,
        Distance = 100,
        SignalStrength = 0.8,
        SignatureClass = "Star",
        DetectedAtUtc = now,
        ExpiresAtUtc = now.AddMinutes(10),
    };

    private static SignalWaveRecord WaveRecord(long sender, long x, long y) => new()
    {
        SenderShipId = sender,
        SenderPlayerId = sender == 10 ? 1001 : 1002,
        Kind = "scan_pulse",
        OriginX = x,
        OriginY = y,
        AngleStart = 0,
        AngleEnd = 360,
        Speed = 46,
        MaxRadius = 15000,
        CurrentRadius = 100,
        Payload = "",
        CreatedTurn = 0,
        EmittedAtUtc = DateTimeOffset.UtcNow,
    };

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller,
        string slots = "{}",
        string? name = null,
        string? blueprintId = null,
        string state = "{}",
        IReadOnlyList<string>? properties = null) => new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = name ?? $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = slots,
            BlueprintId = blueprintId,
            State = state,
            ControllerPlayerId = controller,
            Properties = properties ?? [],
        };

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;

    private static PolarRadarSnapshotDto Snapshot(IResult result)
    {
        Assert.Equal(200, StatusOf(result));
        return Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
    }

    [Fact]
    public async Task PolarRadar_contacts_expose_names_colors_navigation_and_mask_unknown_passive()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001, name: "Мой корабль"),
            Entity(30, EntityTemplates.PlayerShip, 100, 0, controller: 1001, name: "Буровой"),
            Entity(40, EntityTemplates.RockyPlanet, 5000, 0, controller: null, name: "Планета-40"),
            Entity(42, EntityTemplates.GasPlanet, 6000, 0, controller: null, name: "Газ-42"),
            Entity(50, EntityTemplates.RockyPlanet, 100, 0, controller: null, name: "Скрытая"),
        ]);

        var nav = new NavigationRepository(test.ConnectionString);
        await nav.SetCourseAsync(30, 300, 400, 9, CancellationToken.None);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var now = DateTimeOffset.UtcNow;
        await discovery.UpsertAsync(1001, 40, EntityTemplates.RockyPlanet, Codec.EncodeStable(5000, 0),
            5000, 0, now, CancellationToken.None);
        await discovery.UpsertAsync(1001, 42, EntityTemplates.GasPlanet, Codec.EncodeStable(6000, 0),
            6000, 0, now, CancellationToken.None);

        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "receive", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        var turnRepo = new TurnStateRepository(test.ConnectionString);
        var stats = new ShipStatsProvider(world);
        var options = new RadarOptions();
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;

        var snapshot = Snapshot(await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            options, timing, Codec, stats, discovery));

        Assert.Equal("Мой корабль", snapshot.Observer.DisplayName);
        Assert.Equal(EntityTemplates.PlayerShip, snapshot.Observer.TemplateName);

        var own = snapshot.Contacts.Single(c => c.EntityId == "30");
        Assert.Equal("Буровой", own.Name);
        var ownVisual = EntityIconRecipe.Describe(EntityTemplates.GetMapKind(EntityTemplates.PlayerShip), 30);
        Assert.Equal(ownVisual.PrimaryHex, own.PrimaryColor);
        Assert.Equal(ownVisual.AccentHex, own.AccentColor);
        Assert.False(own.HasRings);
        Assert.True(own.InTransit);
        Assert.Equal("target", own.CourseMode);
        Assert.Equal(63, own.HeadingDeg);
        Assert.Equal(Codec.EncodeStable(300, 400), own.TargetGlyph);
        Assert.Equal(9, own.Speed ?? -1);

        var planet = snapshot.Contacts.Single(c => c.EntityId == "40");
        Assert.Equal("Планета-40", planet.Name);
        var planetVisual = EntityIconRecipe.Describe(EntityTemplates.MapKindRockyPlanet, 40);
        Assert.Equal(planetVisual.PrimaryHex, planet.PrimaryColor);
        Assert.False(planet.HasRings);
        Assert.False(planet.InTransit);
        Assert.Null(planet.CourseMode);
        Assert.Null(planet.HeadingDeg);
        Assert.Null(planet.TargetGlyph);
        Assert.Null(planet.Speed);

        var gas = snapshot.Contacts.Single(c => c.EntityId == "42");
        Assert.Equal("Газ-42", gas.Name);
        Assert.True(gas.HasRings);
        Assert.Equal(EntityIconRecipe.Describe(EntityTemplates.MapKindGasPlanet, 42).PrimaryHex, gas.PrimaryColor);

        var unknown = snapshot.Contacts.Single(c => c.EntityId == "50");
        Assert.Equal("unknown", unknown.Kind);
        Assert.Equal("passive", unknown.Source);
        Assert.Null(unknown.Name);
        Assert.Null(unknown.PrimaryColor);
        Assert.Null(unknown.AccentColor);
        Assert.False(unknown.HasRings);
        Assert.False(unknown.InTransit);
        Assert.Null(unknown.CourseMode);
        Assert.Null(unknown.HeadingDeg);
        Assert.Null(unknown.TargetGlyph);
        Assert.Null(unknown.Speed);

        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(snapshot, Json));
    }

    private static int Mod(int value, int modulo)
    {
        var result = value % modulo;
        return result < 0 ? result + modulo : result;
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
