using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class RadarDiscoveriesTests
{
    private static readonly GlyphCodec Codec = new("radar-discoveries-test-secret");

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
    public async Task Scan_echo_persists_composition_snapshot_and_updates_last_scanned_without_overwriting_discovered_at()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var planetSlots = Slots(
            (SubstanceLedgers.Protium, 600UL),
            (new LedgerId(206), 400UL));
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001, name: "Мой корабль"),
            Entity(40, EntityTemplates.RockyPlanet, 5000, 0, controller: null,
                name: "Планета-40", slots: planetSlots),
        ]);

        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "silence", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var echoes = new RadarEchoRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var query = new RadarContactQuery(test.ConnectionString);
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };

        var firstScan = DateTimeOffset.UtcNow.AddMinutes(-30);
        firstScan = DateTimeOffset.FromUnixTimeSeconds(firstScan.ToUnixTimeSeconds());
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
            ArrivalUtc = firstScan.AddSeconds(-1),
        });

        var handler = new SignalWaveTickHandler(
            waves, query, antenna, null, null, Codec, echoes, timing, world, null, discovery);
        var before = DateTimeOffset.UtcNow;
        await handler.ProcessTickAsync(2, null, 1, firstScan, CancellationToken.None);
        var after = DateTimeOffset.UtcNow;

        var first = await discovery.GetAsync(1001, 40, CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal("Планета-40", first!.DisplayName);
        Assert.NotNull(first.CompositionSnapshotJson);
        Assert.NotEqual(string.Empty, first.CompositionSnapshotJson);
        Assert.NotNull(first.LastScannedAtUtc);
        Assert.Equal(firstScan.UtcDateTime, first.LastScannedAtUtc!.Value.UtcDateTime);
        Assert.InRange(first.DiscoveredAtUtc, before.AddSeconds(-1), after.AddSeconds(1));

        using (var doc = JsonDocument.Parse(first.CompositionSnapshotJson!))
        {
            var root = doc.RootElement;
            Assert.Equal("1000", root.GetProperty("totalMass").GetString());
            var tiers = root.GetProperty("tiers").EnumerateArray().Select(e => e.GetInt32()).ToList();
            Assert.Equal([1, 2], tiers);
            var lines = root.GetProperty("composition").EnumerateArray().ToList();
            Assert.Equal(2, lines.Count);
            var protium = lines.Single(line => line.GetProperty("substanceId").GetString() == "101");
            Assert.Equal(SubstanceNames.GetName(SubstanceLedgers.Protium), protium.GetProperty("name").GetString());
            Assert.Equal(1, protium.GetProperty("tier").GetInt32());
            Assert.Equal("600", protium.GetProperty("amount").GetString());
            Assert.Equal(600, protium.GetProperty("sharePermille").GetInt32());
            var helios = lines.Single(line => line.GetProperty("substanceId").GetString() == "206");
            Assert.Equal("400", helios.GetProperty("amount").GetString());
            Assert.Equal(400, helios.GetProperty("sharePermille").GetInt32());
        }

        var discoveredAtUtc = first.DiscoveredAtUtc;
        var secondScan = firstScan.AddMinutes(10);
        await waves.AddPendingEchoAsync(new PendingEchoRecord
        {
            SenderPlayerId = 1001,
            SenderShipId = 10,
            TargetEntityId = 40,
            TargetX = 5000,
            TargetY = 0,
            TargetTemplate = EntityTemplates.RockyPlanet,
            HitTurn = 2,
            ArrivalTurn = 2,
            WaveId = 8,
            ArrivalUtc = secondScan.AddSeconds(-1),
        });
        await handler.ProcessTickAsync(3, null, 1, secondScan, CancellationToken.None);

        var second = await discovery.GetAsync(1001, 40, CancellationToken.None);
        Assert.NotNull(second);
        Assert.Equal(discoveredAtUtc, second!.DiscoveredAtUtc);
        Assert.Equal(secondScan.UtcDateTime, second.LastScannedAtUtc!.Value.UtcDateTime);
        Assert.Equal(first.CompositionSnapshotJson, second.CompositionSnapshotJson);
        Assert.Equal("Планета-40", second.DisplayName);
    }

    [Fact]
    public async Task Discoveries_endpoint_returns_all_bodies_fallback_snapshot_system_and_isolation()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        var records = new List<WorldEntityRecord>
        {
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001, name: "Мой корабль"),
            Entity(20, EntityTemplates.PlayerShip, 0, 0, controller: 1002, name: "Чужой корабль"),
            Entity(1, EntityTemplates.Star, 1000, 0, controller: null, name: "Звезда-1",
                slots: Slots((SubstanceLedgers.Protium, 50UL))),
        };
        for (var i = 0; i < 29; i++)
        {
            var id = 100 + i;
            var slots = id == 100
                ? Slots((SubstanceLedgers.Protium, 600UL), (new LedgerId(206), 400UL))
                : Slots((SubstanceLedgers.Protium, 100UL));
            long? parent = id == 128 ? null : 1;
            records.Add(Entity(id, EntityTemplates.RockyPlanet, 2000 + i * 100, 0,
                controller: null, name: $"Планета-{id}", slots: slots, parentId: parent));
        }
        records.Add(Entity(200, EntityTemplates.RockyPlanet, 9000, 0, controller: null,
            name: "Чужая планета", slots: Slots((SubstanceLedgers.Protium, 100UL))));
        await world.BulkInsertAsync(records);

        var baseTime = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 7200);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        await discovery.UpsertAsync(1001, 1, EntityTemplates.Star,
            Codec.EncodeStable(1000, 0), 1000, 0, baseTime, CancellationToken.None);
        for (var i = 0; i < 29; i++)
        {
            var id = 100 + i;
            var x = 2000 + i * 100;
            await discovery.UpsertAsync(1001, id, EntityTemplates.RockyPlanet,
                Codec.EncodeStable(x, 0), x, 0, baseTime.AddSeconds(1 + i), CancellationToken.None);
        }
        await discovery.UpsertAsync(1002, 200, EntityTemplates.RockyPlanet,
            Codec.EncodeStable(9000, 0), 9000, 0, baseTime, CancellationToken.None);

        // Старые записи без снимка остаются NULL.
        var oldRecord = await discovery.GetAsync(1001, 101, CancellationToken.None);
        Assert.NotNull(oldRecord);
        Assert.Null(oldRecord!.DisplayName);
        Assert.Null(oldRecord.CompositionSnapshotJson);
        Assert.Null(oldRecord.LastScannedAtUtc);

        // Планета 100 получает снимок и last_scanned_at_utc, discovered_at_utc не меняется.
        var snapshotJson = """
            {"totalMass":"777","tiers":[2],"composition":[{"substanceId":"206","name":"Helios","tier":2,"amount":"777","sharePermille":1000}]}
            """;
        var scannedAt = baseTime.AddMinutes(5);
        Assert.True(await discovery.RecordIfStaticAsync(
            1001, 100, EntityTemplates.RockyPlanet, 2000, 0, Codec.EncodeStable(2000, 0),
            "Снимок-100", snapshotJson, scannedAt, CancellationToken.None));

        var nav = new NavigationRepository(test.ConnectionString);
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var result = await RadarDiscoveriesEndpoint.HandleAsync(
            http, null, world, discovery, nav, Codec, CancellationToken.None);
        Assert.Equal(200, StatusOf(result));
        var response = Assert.IsType<RadarDiscoveriesDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        Assert.Equal("10", response.ObserverEntityId);
        Assert.Equal(30, response.Total);
        Assert.Equal(30, response.Discoveries.Count);
        Assert.DoesNotContain(response.Discoveries, item => item.EntityId == "200");
        Assert.Contains(response.Discoveries, item => item.EntityId == "1");
        Assert.Contains(response.Discoveries, item => item.EntityId == "128");

        var star = response.Discoveries.Single(item => item.EntityId == "1");
        Assert.Equal("Звезда-1", star.Name);
        Assert.Equal(EntityTemplates.Star, star.Kind);
        Assert.Equal("1", star.SystemEntityId);
        Assert.Equal("Звезда-1", star.SystemName);
        Assert.Equal(Codec.EncodeStable(1000, 0), star.Glyph);
        Assert.Equal(1000, star.Distance, 3);
        Assert.Equal(0, star.BearingDeg, 3);
        Assert.Equal("currentFallback", star.CompositionSource);
        Assert.NotEmpty(star.Composition);

        var snapshotBody = response.Discoveries.Single(item => item.EntityId == "100");
        Assert.Equal("Снимок-100", snapshotBody.Name);
        Assert.Equal("snapshot", snapshotBody.CompositionSource);
        Assert.Equal("777", snapshotBody.TotalMass);
        Assert.Equal([2], snapshotBody.Tiers);
        var snapshotLine = Assert.Single(snapshotBody.Composition);
        Assert.Equal("206", snapshotLine.SubstanceId);
        Assert.Equal("777", snapshotLine.Amount);
        Assert.Equal(1000, snapshotLine.SharePermille);
        Assert.NotNull(snapshotBody.LastScannedAtUtc);
        Assert.Equal(scannedAt.UtcDateTime, snapshotBody.LastScannedAtUtc!.Value.UtcDateTime);

        var fallback = response.Discoveries.Single(item => item.EntityId == "101");
        Assert.Equal("Планета-101", fallback.Name);
        Assert.Equal(EntityTemplates.RockyPlanet, fallback.Kind);
        Assert.Equal("1", fallback.SystemEntityId);
        Assert.Equal("Звезда-1", fallback.SystemName);
        Assert.Equal(Codec.EncodeStable(2100, 0), fallback.Glyph);
        Assert.Equal(2100, fallback.Distance, 3);
        Assert.Equal(0, fallback.BearingDeg, 3);
        Assert.Null(fallback.LastScannedAtUtc);
        Assert.Equal("currentFallback", fallback.CompositionSource);
        Assert.Equal("100", fallback.TotalMass);
        Assert.Equal([1], fallback.Tiers);
        var fallbackLine = Assert.Single(fallback.Composition);
        Assert.Equal("101", fallbackLine.SubstanceId);
        Assert.Equal("100", fallbackLine.Amount);
        Assert.Equal(1000, fallbackLine.SharePermille);
        var visual = EntityIconRecipe.Describe(EntityTemplates.MapKindRockyPlanet, 101);
        Assert.Equal(visual.PrimaryHex, fallback.PrimaryColor);
        Assert.Equal(visual.AccentHex, fallback.AccentColor);
        Assert.Equal(visual.HasRings, fallback.HasRings);

        var orphan = response.Discoveries.Single(item => item.EntityId == "128");
        Assert.Null(orphan.SystemEntityId);
        Assert.Null(orphan.SystemName);

        AssertNoRawCoordinates(JsonSerializer.SerializeToElement(response));

        // Пагинация: total остаётся общим, лимит и offset режут список.
        var pageHttp = new DefaultHttpContext();
        pageHttp.Items["Player"] = Player;
        pageHttp.Request.QueryString = new QueryString("?limit=5&offset=2");
        var pageResult = await RadarDiscoveriesEndpoint.HandleAsync(
            pageHttp, null, world, discovery, nav, Codec, CancellationToken.None);
        Assert.Equal(200, StatusOf(pageResult));
        var page = Assert.IsType<RadarDiscoveriesDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(pageResult).Value);
        Assert.Equal(30, page.Total);
        Assert.Equal(
            ["101", "102", "103", "104", "105"],
            page.Discoveries.Select(item => item.EntityId).ToArray());

        // 401 без игрока, 503 без PostgreSQL, 403 чужая сущность, 400 битый id.
        var unauthorized = await RadarDiscoveriesEndpoint.HandleAsync(
            new DefaultHttpContext(), null, world, discovery, nav, Codec, CancellationToken.None);
        Assert.Equal(401, StatusOf(unauthorized));

        var unavailable = await RadarDiscoveriesEndpoint.HandleAsync(
            http, null, null, discovery, nav, Codec, CancellationToken.None);
        Assert.Equal(503, StatusOf(unavailable));

        var foreign = await RadarDiscoveriesEndpoint.HandleAsync(
            http, "20", world, discovery, nav, Codec, CancellationToken.None);
        Assert.Equal(403, StatusOf(foreign));

        var badId = await RadarDiscoveriesEndpoint.HandleAsync(
            http, "abc", world, discovery, nav, Codec, CancellationToken.None);
        Assert.Equal(400, StatusOf(badId));
    }

    private static string Slots(params (LedgerId Ledger, ulong Amount)[] materials)
    {
        var dict = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        for (var i = 0; i < materials.Length; i++)
            dict[$"n{i + 1}"] = new(materials[i].Ledger, new UInt128(0, materials[i].Amount));
        var node = new SlotNode { BlueprintId = "bp_test", Materials = dict };
        return BlueprintSerializer.Serialize(node);
    }

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller,
        string? name = null,
        string slots = "{}",
        long? parentId = null) => new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = name ?? $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = slots,
            ParentEntityId = parentId,
            ControllerPlayerId = controller,
        };

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;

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
