using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class RadarContactOwnBlocksTests
{
    private static readonly GlyphCodec Codec = new("radar-contact-own-test-secret");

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

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public async Task Own_contact_has_navigation_fuel_cargo_and_no_raw_coordinates()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var speed = properties.Add(
                "Скорость", [SubstanceLedgers.Protium], "speed", null);
            var tank = properties.Add(
                "Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "10000" });
            var fuel = properties.Add(
                "Топливо", [SubstanceLedgers.Protium], "fuel", null);
            var cargo = properties.Add(
                "Трюм", [SubstanceLedgers.Protium], "cargo",
                new Dictionary<string, string> { ["capacity"] = "1000" });

            var shipNode = new SlotNode
            {
                BlueprintId = "bp_ship_10",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
                },
            };
            var planetNode = new SlotNode
            {
                BlueprintId = "bp_planet_40",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 600)),
                    ["n2"] = new(new LedgerId(206), new UInt128(0, 400)),
                },
            };

            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: BlueprintSerializer.Serialize(shipNode),
                    properties: [speed.Id, tank.Id, fuel.Id, cargo.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"150\"}}"),
                Entity(40, EntityTemplates.RockyPlanet, 5000, 0, controller: null,
                    slots: BlueprintSerializer.Serialize(planetNode), name: "Планета-40",
                    blueprintId: "bp_planet_40"),
                Entity(41, EntityTemplates.RockyPlanet, 6000, 0, controller: null,
                    slots: BlueprintSerializer.Serialize(planetNode), name: "Планета-41"),
            ]);

            var ledger = test.Ledger;
            var shipEid = new EntityId(10);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Protium, 500);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Slag, 10);
            await CreditAsync(ledger, shipEid, new LedgerId(206), 50);

            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(10, 300, 400, 5, CancellationToken.None);
            var antenna = new AntennaRepository(test.ConnectionString);
            await antenna.SetWithUtcAsync(10, "silence", 0, null);
            var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
            var options = new RadarOptions();
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var fuelProfile = new ShipFuelProfile(world, properties, ledger, null);
            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;

            var before = DateTimeOffset.UtcNow;
            var ownResult = await RadarContactEndpoint.HandleAsync(
                http, "10", null, world, discovery, nav, options, Codec,
                stats, fuelProfile, ledger, properties, antenna);
            Assert.Equal(200, StatusOf(ownResult));
            var card = Assert.IsType<RadarContactDetailsDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(ownResult).Value);
            Assert.Equal("own", card.Source);
            Assert.NotNull(card.Navigation);
            var navigation = card.Navigation!;
            Assert.True(navigation.InTransit);
            Assert.Equal("target", navigation.CourseMode);
            Assert.Equal(Codec.EncodeStable(300, 400), navigation.TargetGlyph);
            Assert.Equal(53, navigation.HeadingDeg);
            Assert.True(navigation.MaxSpeed > 0);
            Assert.Equal(navigation.MaxSpeed, navigation.Speed);
            Assert.Equal("ед./ч", navigation.SpeedUnit);
            Assert.Equal("500", navigation.RemainingDistance);
            Assert.NotNull(navigation.EstimatedArrivalUtc);
            var expectedSeconds = Math.Ceiling(500.0 * 3600.0 / navigation.MaxSpeed);
            var delta = (navigation.EstimatedArrivalUtc!.Value - before).TotalSeconds;
            Assert.InRange(delta, expectedSeconds - 60, expectedSeconds + 60);
            Assert.False(navigation.IsDrifting);

            Assert.NotNull(card.Fuel);
            var fuelBlock = card.Fuel!;
            Assert.Equal("150", fuelBlock.Protium);
            Assert.Equal("10000", fuelBlock.TankCapacity);
            Assert.Equal("350", fuelBlock.CargoProtium);
            Assert.Equal("10", fuelBlock.Slag);
            Assert.True(fuelBlock.InTransit);
            Assert.NotEqual("0", fuelBlock.BurnPerHour);
            Assert.Equal("0", fuelBlock.HarvestPerHour);

            Assert.NotNull(card.Cargo);
            var cargoBlock = card.Cargo!;
            // Шлак (216, 10) тоже лежит свободным остатком в трюме.
            Assert.Equal("410", cargoBlock.Used);
            Assert.Equal("1000", cargoBlock.Capacity);
            Assert.False(cargoBlock.OverCapacity);
            Assert.Equal(3, cargoBlock.Items.Count);
            var protium = Assert.Single(cargoBlock.Items, item => item.LedgerId == "101");
            Assert.Equal(SubstanceNames.GetName(SubstanceLedgers.Protium), protium.Name);
            Assert.Equal(1, protium.Tier);
            Assert.Equal("350", protium.Amount);
            var helios = Assert.Single(cargoBlock.Items, item => item.LedgerId == "206");
            Assert.Equal(2, helios.Tier);
            Assert.Equal("50", helios.Amount);
            var slag = Assert.Single(cargoBlock.Items, item => item.LedgerId == "216");
            Assert.Equal("10", slag.Amount);
            AssertNoRawCoordinates(JsonSerializer.SerializeToElement(card, Json));

            // Charted-планета: composition на месте, own-блоки null.
            await discovery.RecordIfStaticAsync(
                1001, 40, EntityTemplates.RockyPlanet, 5000, 0,
                Codec.EncodeStable(5000, 0), CancellationToken.None);
            var planetResult = await RadarContactEndpoint.HandleAsync(
                http, "40", null, world, discovery, nav, options, Codec,
                stats, fuelProfile, ledger, properties, antenna);
            Assert.Equal(200, StatusOf(planetResult));
            var planetCard = Assert.IsType<RadarContactDetailsDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(planetResult).Value);
            Assert.Equal("charted", planetCard.Source);
            Assert.Null(planetCard.Navigation);
            Assert.Null(planetCard.Fuel);
            Assert.Null(planetCard.Cargo);
            Assert.Equal(2, planetCard.Composition.Count);
            AssertNoRawCoordinates(JsonSerializer.SerializeToElement(planetCard, Json));

            // Неразведанная планета за пределами NearPassiveRadius: 403.
            var denied = await RadarContactEndpoint.HandleAsync(
                http, "41", null, world, discovery, nav, options, Codec,
                stats, fuelProfile, ledger, properties, antenna);
            Assert.Equal(403, StatusOf(denied));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static async Task CreditAsync(
        ILedgerService ledger,
        EntityId entity,
        LedgerId ledgerId,
        ulong amount)
    {
        await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, ledgerId);
        await ledger.CreateAccountAsync(entity, ledgerId);
        await ledger.TransferAsync(
            AccountId.From(SystemEntityIds.BigBang, ledgerId),
            AccountId.From(entity, ledgerId),
            new QuantumMass((UInt128)amount),
            ledger.NextTransferId());
    }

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

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-radar-contact-" + Guid.NewGuid().ToString("N") + ".json");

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
