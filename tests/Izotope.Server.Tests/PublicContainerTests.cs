using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Cargo;
using Izotope.Server.Features.Mechanics.Construction;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.WorldOverview;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class PublicContainerTests
{
    private static readonly AuthenticatedPlayer Player2 = new()
    {
        PlayerId = 1002,
        ShipEntityId = 20,
        DisplayName = "Пилот 2",
    };

    [Fact]
    public void Tank_is_allowed_in_space_construction_and_public_marker_is_explicit()
    {
        Assert.Contains("Tank", ConstructionMath.AllowedCategories("space"));
        var state = $"{{\"{ContainerAccessRules.StateKey}\":{ContainerAccessRules.SerializePublicState(1001, 42)}}}";
        Assert.True(ContainerAccessRules.IsPublicContainer(EntityTemplates.ShipModule, state));
        Assert.False(ContainerAccessRules.IsPublicContainer(EntityTemplates.Ship, state));
        Assert.False(ContainerAccessRules.IsPublicContainer(EntityTemplates.ShipModule, "{}"));
        Assert.False(ContainerAccessRules.IsPublicContainer(
            EntityTemplates.ShipModule, "{\"cargo.container\":{\"public\":false}}"));
    }

    [Fact]
    public async Task Jettison_moves_slag_to_owned_container_marks_public_and_keeps_installed_and_conservation()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var stats = new ShipStatsProvider(world, null, properties, test.Ledger);
            var ledger = test.Ledger;
            var cargo = properties.Add("Трюм", [new LedgerId(315)], "cargo",
                new Dictionary<string, string> { ["capacity"] = "50000" });
            await world.BulkInsertAsync([
                Entity(10, EntityTemplates.Ship, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1000)), properties: [cargo.Id]),
                Entity(30, EntityTemplates.ShipModule, 100, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1)), properties: [cargo.Id]),
            ]);
            await CreditAsync(ledger, 10, new LedgerId(315), 12319);
            await CreditAsync(ledger, 10, new LedgerId(216), 49990);
            await CreditAsync(ledger, 30, new LedgerId(315), 1);
            await SeedPrecursorsAsync(ledger);

            var service = Service(test, world, properties, stats, null, null, ledger);
            var result = await service.JettisonAsync(
                Player, 10, 30, [new ModuleContainerService.JettisonItem("216", "49990")], "jett-1");
            Assert.Equal(200, result.StatusCode);
            Assert.Equal("49990", result.Transferred!.Single().Amount.ToString());
            Assert.Equal("49990", result.ContainerUsed.ToString());
            Assert.Equal("50000", result.ContainerCapacity.ToString());
            Assert.Equal("11319", result.ShipUsed.ToString());
            Assert.False(result.ShipOverCapacity);

            var container = await world.GetEntityWithSlotsAsync(30, CancellationToken.None);
            Assert.NotNull(container);
            Assert.Null(container!.ParentEntityId);
            Assert.Null(container.ControllerPlayerId);
            Assert.True(ContainerAccessRules.IsPublicContainer(EntityTemplates.ShipModule, container.State));
            Assert.Equal(new QuantumMass((UInt128)49990), await ledger.GetBalanceAsync(
                AccountId.From(new EntityId(30), new LedgerId(216))));
            Assert.Equal(new QuantumMass((UInt128)0), await ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), new LedgerId(216))));
            Assert.Equal(new QuantumMass((UInt128)1), await ledger.GetBalanceAsync(
                AccountId.From(new EntityId(30), new LedgerId(315))));
            Assert.Equal(new QuantumMass((UInt128)12319), await ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), new LedgerId(315))));

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);
            var overview = await new PgWorldOverviewProvider(world, Codec, null, ledger).GetOverviewAsync();
            Assert.True(overview.ConservationSummary!.IsBalanced);
            var events = await new PlayerEventRepository(test.ConnectionString).GetForPlayerAsync(1001);
            Assert.Contains(events, item => item.Kind == "container_jettison");
            AssertNoRawCoordinates(result);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Any_player_can_take_and_put_public_container_cargo_within_radius_only()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var stats = new ShipStatsProvider(world, null, properties, test.Ledger);
            var profile = new ShipFuelProfile(world, properties, test.Ledger, null);
            var ledger = test.Ledger;
            var cargo = properties.Add("Трюм", [new LedgerId(315)], "cargo",
                new Dictionary<string, string> { ["capacity"] = "50000" });
            var publicState = $"{{\"{ContainerAccessRules.StateKey}\":{ContainerAccessRules.SerializePublicState(1001, 1)}}}";
            await world.BulkInsertAsync([
                Entity(10, EntityTemplates.Ship, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1000)), properties: [cargo.Id]),
                Entity(20, EntityTemplates.Ship, 1000, 0, controller: 1002,
                    slots: Slots((new LedgerId(315), 1000)), properties: [cargo.Id]),
                Entity(30, EntityTemplates.ShipModule, 100, 0, controller: null,
                    slots: Slots((new LedgerId(315), 1)), properties: [cargo.Id]),
                Entity(31, EntityTemplates.ShipModule, 200, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1)), properties: [cargo.Id]),
            ]);
            await world.ReleaseAsPublicContainerAsync(30, 100, 0, ContainerAccessRules.SerializePublicState(1001, 1));
            _ = publicState;
            await CreditAsync(ledger, 10, new LedgerId(216), 49990);
            await CreditAsync(ledger, 30, new LedgerId(216), 49990);
            await CreditAsync(ledger, 30, new LedgerId(315), 1);

            var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
            var service = Service(test, world, properties, stats, discovery, null, ledger);
            var contact = await RadarContactEndpoint.HandleAsync(
                HttpWithPlayer(Player2), "30", "20", world, discovery,
                new NavigationRepository(test.ConnectionString), new RadarOptions(), Codec,
                stats, profile, ledger, properties, new AntennaRepository(test.ConnectionString));
            Assert.Equal(200, StatusOf(contact));
            var details = Assert.IsType<RadarContactDetailsDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(contact).Value);
            Assert.True(details.Container!.IsPublic);
            Assert.True(details.Container.CanInteract);
            Assert.Equal(5000, details.Container.InteractRadius);
            Assert.Null(details.Navigation);
            Assert.Null(details.Fuel);
            Assert.NotNull(details.Cargo);
            Assert.Equal("49990", details.Cargo!.Used);

            var take = await service.TransferPublicAsync(Player2, 20, 30, "take", "216", "5000", "xfer-1");
            Assert.Equal(200, take.StatusCode);
            Assert.Equal("44990", take.ContainerUsed.ToString());
            Assert.Equal("5000", take.ShipUsed.ToString());
            Assert.Equal(new QuantumMass((UInt128)44990), await ledger.GetBalanceAsync(
                AccountId.From(new EntityId(30), new LedgerId(216))));
            // shell 315 of container stays intact: no free 315 to take
            var shellTake = await service.TransferPublicAsync(Player2, 20, 30, "take", "315", "1", "xfer-2");
            Assert.Equal(409, shellTake.StatusCode);
            Assert.Equal("insufficient_container", shellTake.Code);

            var put = await service.TransferPublicAsync(Player2, 20, 30, "put", "216", "1000", "xfer-3");
            Assert.Equal(200, put.StatusCode);
            Assert.Equal("45990", put.ContainerUsed.ToString());
            Assert.Equal("4000", put.ShipUsed.ToString());

            // non-public ShipModule is still forbidden
            var forbidden = await service.TransferPublicAsync(Player2, 20, 31, "take", "216", "1", "xfer-4");
            Assert.Equal(403, forbidden.StatusCode);

            // move player2 ship beyond interaction radius
            await new NavigationRepository(test.ConnectionString).UpdateShipPositionAsync(20, 6000, 0, false);
            await discovery.RecordIfStaticAsync(
                1002, 30, EntityTemplates.ShipModule, 100, 0, Codec.EncodeStable(100, 0),
                "Контейнер", null, DateTimeOffset.UtcNow, compositionRevealed: true);
            var tooFar = await service.TransferPublicAsync(Player2, 20, 30, "take", "216", "1", "xfer-5");
            Assert.Equal(409, tooFar.StatusCode);
            Assert.Equal("too_far", tooFar.Code);
            Assert.NotNull(tooFar.Distance);
            Assert.Equal("5000", tooFar.MaxDistance);
            var farContact = await RadarContactEndpoint.HandleAsync(
                HttpWithPlayer(Player2), "30", "20", world, discovery,
                new NavigationRepository(test.ConnectionString), new RadarOptions(), Codec,
                stats, profile, ledger, properties, new AntennaRepository(test.ConnectionString));
            Assert.Equal(200, StatusOf(farContact));
            var farDetails = Assert.IsType<RadarContactDetailsDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(farContact).Value);
            Assert.False(farDetails.Container!.CanInteract);
            Assert.Null(farDetails.Cargo);
            AssertNoRawCoordinates(farDetails);
            AssertNoRawCoordinates(tooFar);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Scan_pulse_charts_static_container_while_interstellar_scan_does_not()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var world = new WorldRepository(test.ConnectionString);
        const long nowTurn = 1;
        var state = $"{{\"{ContainerAccessRules.StateKey}\":{ContainerAccessRules.SerializePublicState(1001, nowTurn)}}}";
        await world.BulkInsertAsync([
            Entity(10, EntityTemplates.Ship, 0, 0, controller: 1001),
            Entity(30, EntityTemplates.ShipModule, 1000, 0, controller: null, state: state),
        ]);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var echoRepo = new RadarEchoRepository(test.ConnectionString);
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var handler = new SignalWaveTickHandler(
            waves, new RadarContactQuery(test.ConnectionString),
            new AntennaRepository(test.ConnectionString), null, null, Codec,
            echoRepo, timing, world, null, discovery);
        var now = DateTimeOffset.UtcNow;

        await waves.CreateWaveAsync(new SignalWaveRecord
        {
            SenderShipId = 10, SenderPlayerId = 1001, Kind = "interstellar_scan",
            OriginX = 0, OriginY = 0, AngleStart = 0, AngleEnd = 360,
            Speed = 108_000_000, MaxRadius = 400_000, CreatedTurn = 1, EmittedAtUtc = now,
        });
        await handler.ProcessTickAsync(2, new RealtimeBuffer(), 1, now, CancellationToken.None);
        await handler.ProcessTickAsync(3, new RealtimeBuffer(), 1, now.AddSeconds(2), CancellationToken.None);
        Assert.Null(await discovery.GetAsync(1001, 30, CancellationToken.None));

        await waves.CreateWaveAsync(new SignalWaveRecord
        {
            SenderShipId = 10, SenderPlayerId = 1001, Kind = "scan_pulse",
            OriginX = 0, OriginY = 0, AngleStart = 0, AngleEnd = 360,
            Speed = 3_600_000, MaxRadius = 2000, CreatedTurn = 4, EmittedAtUtc = now.AddSeconds(3),
        });
        await handler.ProcessTickAsync(4, new RealtimeBuffer(), 1, now.AddSeconds(3), CancellationToken.None);
        await handler.ProcessTickAsync(5, new RealtimeBuffer(), 1, now.AddSeconds(5), CancellationToken.None);
        var record = await discovery.GetAsync(1001, 30, CancellationToken.None);
        Assert.NotNull(record);
        Assert.True(record!.CompositionRevealed);
        Assert.Equal(EntityTemplates.ShipModule, record.EntityKind);
    }

    private static ModuleContainerService Service(
        PostgresLedgerTestContext test,
        WorldRepository world,
        PropertyFileStore properties,
        ShipStatsProvider stats,
        PlayerDiscoveryRepository? discovery,
        PlayerEventRepository? events,
        ILedgerService ledger) => new(
        world, new EntityCommandGate(), ledger, properties, stats,
        discovery ?? new PlayerDiscoveryRepository(test.ConnectionString),
        events ?? new PlayerEventRepository(test.ConnectionString),
        new RealtimeBuffer(), null, new TurnStateRepository(test.ConnectionString),
        new NavigationRepository(test.ConnectionString), Codec);

    private static DefaultHttpContext HttpWithPlayer(AuthenticatedPlayer player)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = player;
        return http;
    }

    private static async Task SeedPrecursorsAsync(ILedgerService ledger)
    {
        foreach (var precursor in SubstanceLedgers.AllPrecursors)
        {
            await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, precursor);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, precursor);
            await ledger.TransferAsync(
                AccountId.From(SystemEntityIds.BigBang, precursor),
                AccountId.From(SystemEntityIds.FreeSpace, precursor),
                new QuantumMass(UInt128.One), ledger.NextTransferId());
        }
    }

    private static void AssertNoRawCoordinates(object value)
    {
        var json = JsonSerializer.Serialize(value, Json);
        foreach (var forbidden in new[] { "\"x\":", "\"y\":", "targetX", "targetY", "originX", "originY" })
            Assert.DoesNotContain(forbidden, json);
    }
}
