using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class ScanEchoClassificationTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly HashSet<string> ForbiddenCoordinateFields = new(StringComparer.OrdinalIgnoreCase) { "x", "y", "originX", "originY", "currentX", "currentY", "targetX", "targetY" };
    private static readonly GlyphCodec Codec = new("scan-echo-classification-test");
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public async Task Echo_classifies_new_repeat_and_transient_and_snapshot_keeps_charted()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(40, EntityTemplates.RockyPlanet, 5000, 0, controller: null),
            Entity(41, EntityTemplates.PlayerShip, 5000, 1000, controller: 1002),
        ]);

        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "silence", 0, null);
        var query = new RadarContactQuery(test.ConnectionString);
        var nav = new NavigationRepository(test.ConnectionString);
        var turnRepo = new TurnStateRepository(test.ConnectionString);
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var now = DateTimeOffset.UtcNow;

        await waves.AddPendingEchoAsync(Pending(40, EntityTemplates.RockyPlanet, 5000, 0, now.AddSeconds(-1), 7));
        await waves.AddPendingEchoAsync(Pending(41, EntityTemplates.PlayerShip, 5000, 1000, now.AddSeconds(-1), 7));

        var buffer = new RealtimeBuffer();
        var handler = new SignalWaveTickHandler(
            waves, query, antenna, null, null, Codec, echoes, timing, world, null, discovery);
        await handler.ProcessTickAsync(2, buffer, 1, DateTimeOffset.UtcNow, CancellationToken.None);

        var active = await echoes.GetActiveForObserverAsync(10);
        var planetEcho = Assert.Single(active, e => e.TargetEntityId == 40);
        Assert.True(planetEcho.Charted);
        Assert.Equal("new", planetEcho.DiscoveryStatus);
        Assert.Equal(EntityTemplates.RockyPlanet, planetEcho.SignatureClass);
        var shipEcho = Assert.Single(active, e => e.TargetEntityId == 41);
        Assert.False(shipEcho.Charted);
        Assert.Equal("transient", shipEcho.DiscoveryStatus);
        Assert.Equal("unknown_mass", shipEcho.SignatureClass);

        var events = buffer.Drain()
            .Where(e => e.Type == RealtimeEventTypes.EchoReceived)
            .Select(e => Assert.IsType<PolarEchoDto>(e.Payload))
            .ToList();
        var planetEvent = Assert.Single(events, e => e.EntityId == "40");
        Assert.True(planetEvent.Charted);
        Assert.Equal("new", planetEvent.DiscoveryStatus);
        var shipEvent = Assert.Single(events, e => e.EntityId == "41");
        Assert.False(shipEvent.Charted);
        Assert.Equal("transient", shipEvent.DiscoveryStatus);

        // Повторное попадание по той же планете даёт repeat и остаётся charted.
        await waves.AddPendingEchoAsync(Pending(40, EntityTemplates.RockyPlanet, 5000, 0, now.AddSeconds(-1), 8));
        await handler.ProcessTickAsync(3, null, 1, DateTimeOffset.UtcNow, CancellationToken.None);

        var afterRepeat = await echoes.GetActiveForObserverAsync(10);
        var planetEchoes = afterRepeat.Where(e => e.TargetEntityId == 40).OrderBy(e => e.Id).ToList();
        Assert.Equal(2, planetEchoes.Count);
        Assert.Equal("new", planetEchoes[0].DiscoveryStatus);
        Assert.Equal("repeat", planetEchoes[1].DiscoveryStatus);
        Assert.All(planetEchoes, e => Assert.True(e.Charted));
        Assert.Equal("transient", Assert.Single(afterRepeat, e => e.TargetEntityId == 41).DiscoveryStatus);

        // Снимок /api/radar/polar сохраняет charted и discoveryStatus из radar_echoes.
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var snapshotResult = await PolarRadarEndpoint.HandleAsync(
            http, null, world, query, nav, antenna, waves, echoes, null, turnRepo,
            new RadarOptions(), timing, Codec, null, discovery);
        Assert.Equal(200, StatusOf(snapshotResult));
        var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(snapshotResult).Value);
        Assert.Equal(3, snapshot.Echoes.Count);
        var planetSnapshots = snapshot.Echoes.Where(e => e.EntityId == "40").ToList();
        Assert.Equal(2, planetSnapshots.Count);
        Assert.All(planetSnapshots, e =>
        {
            Assert.True(e.Charted);
            Assert.Contains(e.DiscoveryStatus, new[] { "new", "repeat" });
        });
        Assert.Contains(planetSnapshots, e => e.DiscoveryStatus == "new");
        Assert.Contains(planetSnapshots, e => e.DiscoveryStatus == "repeat");
        var shipSnapshot = Assert.Single(snapshot.Echoes, e => e.EntityId == "41");
        Assert.False(shipSnapshot.Charted);
        Assert.Equal("transient", shipSnapshot.DiscoveryStatus);
        Assert.All(planetSnapshots, e => Assert.Equal("RockyPlanet", e.SignatureClass));

        var snapshotJson = JsonSerializer.SerializeToElement(snapshot, Json);
        AssertNoRawCoordinates(snapshotJson);
        Assert.False(snapshotJson.GetProperty("activeScan").GetProperty("active").GetBoolean());
        Assert.Equal(0, snapshotJson.GetProperty("activeScan").GetProperty("pendingEchoes").GetInt32());
        foreach (var echoJson in snapshotJson.GetProperty("echoes").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.String, echoJson.GetProperty("discoveryStatus").ValueKind);
            Assert.Contains(echoJson.GetProperty("charted").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        }

        var echoDto = new PolarEchoDto
        {
            EchoId = 5,
            WaveId = 7,
            EntityId = "40",
            Glyph = Codec.EncodeStable(5000, 0),
            Charted = true,
            BearingDeg = 0,
            Distance = 5000,
            SignalStrength = 1,
            SignatureClass = EntityTemplates.RockyPlanet,
            DiscoveryStatus = "new",
            DetectedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(5),
        };
        var echoJsonContract = JsonSerializer.SerializeToElement(echoDto, Json);
        AssertNoRawCoordinates(echoJsonContract);
        Assert.True(echoJsonContract.GetProperty("charted").GetBoolean());
        Assert.Equal("new", echoJsonContract.GetProperty("discoveryStatus").GetString());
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
            foreach (var item in element.EnumerateArray())
                AssertNoRawCoordinates(item);
    }

    private static PendingEchoRecord Pending(
        long targetId, string template, long x, long y, DateTimeOffset arrivalUtc, long waveId) => new()
        {
            SenderPlayerId = 1001,
            SenderShipId = 10,
            TargetEntityId = targetId,
            TargetX = x,
            TargetY = y,
            TargetTemplate = template,
            HitTurn = 1,
            ArrivalTurn = 1,
            WaveId = waveId,
            ArrivalUtc = arrivalUtc,
        };

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller) => new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = "{}",
            State = "{}",
            ControllerPlayerId = controller,
            Properties = [],
        };

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;
}
