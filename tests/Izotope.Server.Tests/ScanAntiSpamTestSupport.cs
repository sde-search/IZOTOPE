using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Scan;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Tests;

internal static class ScanAntiSpamTestSupport
{
    internal static readonly GlyphCodec Codec = new("scan-anti-spam-test");
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    internal static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    internal static async Task<(
        WorldRepository World,
        PropertyFileStore Properties,
        ShipStatsProvider Stats,
        ShipFuelProfile Profile,
        ScannerCargoFuelService Service,
        ILedgerService Ledger)> SetupAsync(PostgresLedgerTestContext test, string path)
    {
        var world = new WorldRepository(test.ConnectionString);
        var properties = new PropertyFileStore(path);
        var tank = properties.Add(
            "Бак", [SubstanceLedgers.Protium], "tank",
            new Dictionary<string, string> { ["capacity"] = "1000" });
        var cargo = properties.Add(
            "Трюм", [SubstanceLedgers.Protium], "cargo",
            new Dictionary<string, string> { ["capacity"] = "1000" });
        var fuel = properties.Add("Топливо", [SubstanceLedgers.Protium], "fuel", null);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                slots: Slots((SubstanceLedgers.Protium, 10)),
                properties: [tank.Id, cargo.Id, fuel.Id],
                state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"500\"}}"),
        ]);
        var ledger = test.Ledger;
        await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 1200);
        var stats = new ShipStatsProvider(world, null, properties, ledger);
        var profile = new ShipFuelProfile(world, properties, ledger, null);
        var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);
        return (world, properties, stats, profile, service, ledger);
    }

    internal static async Task<PolarRadarSnapshotDto> SnapshotAsync(
        PostgresLedgerTestContext test,
        WorldRepository world,
        PropertyFileStore properties,
        ShipStatsProvider stats,
        ShipFuelProfile profile,
        ILedgerService? ledger,
        RadarTimingOptions? timing = null)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var result = await PolarRadarEndpoint.HandleAsync(
            http, null, world, new RadarContactQuery(test.ConnectionString),
            new NavigationRepository(test.ConnectionString),
            new AntennaRepository(test.ConnectionString),
            new SignalWaveRepository(test.ConnectionString),
            new RadarEchoRepository(test.ConnectionString),
            null, new TurnStateRepository(test.ConnectionString),
            new RadarOptions(), timing ?? new RadarTimingOptions(), Codec, stats,
            fuelProfile: profile, ledger: ledger, propertyStore: properties);
        Assert.Equal(200, StatusOf(result));
        return Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
    }

    internal static async Task<IResult> RunPulseAsync(
        PostgresLedgerTestContext test,
        WorldRepository world,
        PropertyFileStore properties,
        ShipStatsProvider stats,
        ShipFuelProfile profile,
        ScannerCargoFuelService service,
        string kind,
        string message = "",
        RadarTimingOptions? timing = null)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        http.Request.Headers["Idempotency-Key"] = "pulse-idem-" + Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddSingleton<ILedgerService>(test.Ledger);
        http.RequestServices = services.BuildServiceProvider();
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "transmit", 0, null);
        var request = new PulseRequest { AngleStart = 0, AngleEnd = 360, Message = message };
        return await SignalEndpoint.LaunchWaveAsync(
            http, request, kind,
            new NavigationRepository(test.ConnectionString),
            antenna,
            new TurnStateRepository(test.ConnectionString),
            new SignalWaveRepository(test.ConnectionString),
            new PlayerEventRepository(test.ConnectionString),
            new RadarOptions(),
            timing ?? new RadarTimingOptions(),
            stats,
            profile,
            world,
            properties,
            Codec,
            new EntityCommandGate(),
            new RealtimeBuffer(),
            null,
            CancellationToken.None,
            service);
    }

    internal static string Slots(params (LedgerId Ledger, ulong Mass)[] materials)
    {
        var node = new SlotNode
        {
            BlueprintId = "bp_test",
            Materials = materials
                .Select((item, index) => (Key: $"n{index + 1}", Fill: new MaterialFill(item.Ledger, new UInt128(0, item.Mass))))
                .ToDictionary(pair => pair.Key, pair => pair.Fill, StringComparer.Ordinal),
        };
        return BlueprintSerializer.Serialize(node);
    }

    internal static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller,
        string slots = "{}",
        string state = "{}",
        IReadOnlyList<string>? properties = null) => new()
        {
            Id = id,
            TemplateName = template,
            DisplayName = $"Entity {id}",
            X = x,
            Y = y,
            SlotsJson = slots,
            State = state,
            ControllerPlayerId = controller,
            Properties = properties ?? [],
        };

    internal static async Task CreditAsync(
        ILedgerService ledger,
        long entityId,
        LedgerId ledgerId,
        ulong amount)
    {
        await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, ledgerId);
        await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, SubstanceLedgers.Protium);
        await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, SubstanceLedgers.Slag);
        await ledger.CreateAccountAsync(new EntityId((ulong)entityId), ledgerId);
        await ledger.TransferAsync(
            AccountId.From(SystemEntityIds.BigBang, ledgerId),
            AccountId.From(new EntityId((ulong)entityId), ledgerId),
            new QuantumMass((UInt128)amount),
            ledger.NextTransferId());
    }

    internal static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-scan-antispam-" + Guid.NewGuid().ToString("N") + ".json");

    internal static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;
}
