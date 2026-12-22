using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Scan;
using Izotope.Server.Features.WorldOverview;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class InterstellarScanTests
{
    private static readonly GlyphCodec Codec = new("interstellar-scan-test");
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public async Task Interstellar_pulse_without_scan_property_is_403()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var setup = await SetupAsync(test, path, includeScan: false, credit: 1200);
            var result = await RunInterstellarAsync(test, setup, "10");
            Assert.Equal(403, StatusOf(result));
            var body = Body(result);
            Assert.Equal("no_interstellar_scanner", body.GetProperty("code").GetString());
            Assert.Empty(await new SignalWaveRepository(test.ConnectionString).GetActiveWavesAsync());
            Assert.Equal(new QuantumMass((UInt128)1200), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Interstellar_pulse_in_transit_is_409_requires_idle()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var setup = await SetupAsync(test, path, includeScan: true, credit: 1200);
            await new NavigationRepository(test.ConnectionString).SetCourseAsync(10, 100, 100, 5);
            var result = await RunInterstellarAsync(test, setup, "10");
            Assert.Equal(409, StatusOf(result));
            var body = Body(result);
            Assert.Equal("interstellar_requires_idle", body.GetProperty("code").GetString());
            Assert.Equal(new QuantumMass((UInt128)1200), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Interstellar_pulse_while_interstellar_scan_active_is_409()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var setup = await SetupAsync(test, path, includeScan: true, credit: 1200);
            var waves = new SignalWaveRepository(test.ConnectionString);
            var waveId = await waves.CreateWaveAsync(new SignalWaveRecord
            {
                SenderShipId = 10,
                SenderPlayerId = 1001,
                Kind = "interstellar_scan",
                OriginX = 0,
                OriginY = 0,
                AngleStart = 0,
                AngleEnd = 360,
                Speed = 108_000_000,
                MaxRadius = 400_000,
                CreatedTurn = 1,
                EmittedAtUtc = DateTimeOffset.UtcNow,
            });
            var active = await waves.GetActiveScanAsync(10, DateTimeOffset.UtcNow);
            Assert.True(active.Active);
            Assert.Equal("interstellar_scan", active.Kind);

            var result = await RunInterstellarAsync(test, setup, "10");
            Assert.Equal(409, StatusOf(result));
            var body = Body(result);
            Assert.Equal("scan_in_progress", body.GetProperty("code").GetString());
            Assert.Equal(waveId, body.GetProperty("activeWaveId").GetInt64());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Interstellar_pulse_needs_200_cargo_protium_even_with_40000_in_tank()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var setup = await SetupAsync(test, path, includeScan: true, credit: 40150, fill: 40000);
            var result = await RunInterstellarAsync(test, setup, "10");
            Assert.Equal(409, StatusOf(result));
            var body = Body(result);
            Assert.Equal("insufficient_cargo_protium", body.GetProperty("code").GetString());
            Assert.Equal("200", body.GetProperty("need").GetString());
            Assert.Equal("150", body.GetProperty("available").GetString());
            Assert.Equal(new QuantumMass((UInt128)40150), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Interstellar_pulse_spends_200_cargo_protium_to_slag_keeps_tank_fill_and_balance()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var setup = await SetupAsync(test, path, includeScan: true, credit: 1200, fill: 500);
            var result = await RunInterstellarAsync(test, setup, "10");
            Assert.Equal(200, StatusOf(result));
            var body = Body(result);
            Assert.Equal("interstellar_scan", body.GetProperty("kind").GetString());
            Assert.Equal("200", body.GetProperty("fuelSpent").GetString());
            Assert.Equal("500", body.GetProperty("cargoProtium").GetString());
            Assert.Equal("10", body.GetProperty("fuelPayerEntityId").GetString());
            Assert.Equal("cargo", body.GetProperty("resourceSource").GetString());
            Assert.Equal(200_000, body.GetProperty("maxRadius").GetInt64());
            Assert.Equal(108_000_000, body.GetProperty("speed").GetInt64());
            Assert.Equal(30_000, body.GetProperty("speedPerSec").GetInt64());

            Assert.Equal(new QuantumMass((UInt128)1000), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(new QuantumMass((UInt128)200), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));
            var entity = await setup.World.GetEntityWithSlotsAsync(10, CancellationToken.None);
            Assert.True(FuelTankFill.TryReadState(entity!.State, out var fillAfter, out _));
            Assert.Equal(new UInt128(0, 500), fillAfter);

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);
            var overview = await new PgWorldOverviewProvider(setup.World, Codec, null, test.Ledger).GetOverviewAsync();
            Assert.True(overview.ConservationSummary!.IsBalanced);

            var snapshot = await SnapshotAsync(test, setup, scope: "galaxy");
            Assert.True(snapshot.Scanner.Interstellar.Available);
            Assert.Equal(101, snapshot.Scanner.Interstellar.PulseSubstanceId);
            Assert.Equal("200", snapshot.Scanner.Interstellar.PulseCost);
            Assert.Equal(2, snapshot.Scanner.Interstellar.PulseCostMultiplier);
            Assert.Equal(200_000, snapshot.Scanner.Interstellar.BaseRange360);
            Assert.Equal(5_200_000, snapshot.Scanner.Interstellar.MaxBeamRange);
            Assert.Equal(30_000, snapshot.Scanner.Interstellar.WaveSpeedUnitsPerSec, 3);
            Assert.Equal("cargo", snapshot.Scanner.Interstellar.ResourceSource);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Stationary_module_without_cargo_uses_flagship_cargo_for_interstellar_pulse()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var setup = await SetupAsync(test, path, includeScan: true, credit: 1200, fill: 500);
            var scan = setup.Properties.List().Single(p => p.Reader == "scan");
            var module = Entity(30, EntityTemplates.ShipModule, 100, 0, controller: 1001,
                slots: Slots((new LedgerId(212), 1UL)), properties: [scan.Id]);
            await setup.World.BulkInsertAsync([module]);
            await test.Ledger.CreateAccountAsync(new EntityId(30), SubstanceLedgers.Protium);

            var result = await RunInterstellarAsync(test, setup, "30");
            Assert.Equal(200, StatusOf(result));
            var body = Body(result);
            Assert.Equal("10", body.GetProperty("fuelPayerEntityId").GetString());
            Assert.Equal("flagship_cargo", body.GetProperty("resourceSource").GetString());
            Assert.Equal("500", body.GetProperty("cargoProtium").GetString());
            Assert.Equal(new QuantumMass((UInt128)1000), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(new QuantumMass(UInt128.Zero), await test.Ledger.GetBalanceAsync(
                AccountId.From(new EntityId(30), SubstanceLedgers.Protium)));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static async Task<Setup> SetupAsync(
        PostgresLedgerTestContext test, string path, bool includeScan, ulong credit, ulong fill = 500)
    {
        var world = new WorldRepository(test.ConnectionString);
        var properties = new PropertyFileStore(path);
        var tank = properties.Add("Бак", [SubstanceLedgers.Protium], "tank",
            new Dictionary<string, string> { ["capacity"] = "100000" });
        var cargo = properties.Add("Трюм", [SubstanceLedgers.Protium], "cargo",
            new Dictionary<string, string> { ["capacity"] = "100000" });
        var fuel = properties.Add("Топливо", [SubstanceLedgers.Protium], "fuel", null);
        var scan = properties.Add("Межзвёздное сканирование", [new LedgerId(212)], "scan", null);
        var attached = new List<string> { tank.Id, cargo.Id, fuel.Id };
        if (includeScan) attached.Add(scan.Id);

        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                slots: Slots((SubstanceLedgers.Protium, 10UL), (new LedgerId(212), 1UL)),
                state: $"{{\"fuel.tank\":{{\"v\":\"2\",\"fill\":\"{fill}\"}}}}",
                properties: attached),
        ]);
        await EmitPrecursorsAsync(test.Ledger);
        await CreditAsync(test.Ledger, 10, SubstanceLedgers.Protium, credit);
        var stats = new ShipStatsProvider(world, null, properties, test.Ledger);
        var profile = new ShipFuelProfile(world, properties, test.Ledger, null);
        var fuelService = new ScannerCargoFuelService(world, properties, test.Ledger, stats, profile);
        return new Setup(world, properties, stats, profile, fuelService);
    }

    private sealed record Setup(
        WorldRepository World,
        PropertyFileStore Properties,
        ShipStatsProvider Stats,
        ShipFuelProfile Profile,
        ScannerCargoFuelService FuelService);

    private static async Task<IResult> RunInterstellarAsync(
        PostgresLedgerTestContext test, Setup setup, string entityId)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        http.Request.Headers["Idempotency-Key"] = "interstellar-idem-" + Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddSingleton<ILedgerService>(test.Ledger);
        http.RequestServices = services.BuildServiceProvider();
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(long.Parse(entityId), "transmit", 0, null);
        var request = new PulseRequest
        {
            AngleStart = 0,
            AngleEnd = 360,
            EntityId = entityId,
            Mode = "interstellar",
        };
        return await SignalEndpoint.LaunchWaveAsync(
            http, request, "scan_pulse",
            new NavigationRepository(test.ConnectionString), antenna,
            new TurnStateRepository(test.ConnectionString),
            new SignalWaveRepository(test.ConnectionString),
            new PlayerEventRepository(test.ConnectionString),
            new RadarOptions(), new RadarTimingOptions(),
            setup.Stats, setup.Profile, setup.World, setup.Properties,
            Codec, new EntityCommandGate(), new RealtimeBuffer(), null,
            CancellationToken.None, setup.FuelService);
    }

    private static async Task<PolarRadarSnapshotDto> SnapshotAsync(
        PostgresLedgerTestContext test, Setup setup, string scope)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var result = await PolarRadarEndpoint.HandleAsync(
            http, null, setup.World, new RadarContactQuery(test.ConnectionString),
            new NavigationRepository(test.ConnectionString),
            new AntennaRepository(test.ConnectionString),
            new SignalWaveRepository(test.ConnectionString),
            new RadarEchoRepository(test.ConnectionString),
            null, new TurnStateRepository(test.ConnectionString),
            new RadarOptions(), new RadarTimingOptions(), Codec, setup.Stats,
            fuelProfile: setup.Profile, ledger: test.Ledger, propertyStore: setup.Properties,
            scannerFuel: setup.FuelService, scope: scope);
        Assert.Equal(200, StatusOf(result));
        return Assert.IsType<PolarRadarSnapshotDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
    }

    private static JsonElement Body(IResult result) =>
        JsonSerializer.SerializeToElement(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);

    private static async Task EmitPrecursorsAsync(ILedgerService ledger)
    {
        foreach (var precursor in SubstanceLedgers.AllPrecursors)
        {
            await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, precursor);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, precursor);
            await ledger.TransferAsync(
                AccountId.From(SystemEntityIds.BigBang, precursor),
                AccountId.From(SystemEntityIds.FreeSpace, precursor),
                new QuantumMass((UInt128)1), ledger.NextTransferId());
        }
    }
}
