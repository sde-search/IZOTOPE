using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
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

namespace Izotope.Server.Tests;

public class ScannerCargoFuelTests
{
    private static readonly GlyphCodec Codec = new("scanner-cargo-fuel-test");
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public void Core_math_tank_uses_resolve_and_no_tank_uses_free_balance_only()
    {
        var tank = Property("p_tank", "tank", new Dictionary<string, string> { ["capacity"] = "1000" });
        var cargo = Property("p_cargo", "cargo", null);

        var withTank = ScannerCargoFuelMath.Resolve(
            [tank, cargo],
            "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"500\"}}",
            balanceProtium: 600,
            installedProtium: 0,
            hullTankCapacity: 99999);
        Assert.True(withTank.HasCargo);
        Assert.True(withTank.HasTank);
        Assert.Equal(new UInt128(0, 500), withTank.Fill);
        Assert.Equal(new UInt128(0, 100), withTank.CargoProtium);

        var installedAboveFill = ScannerCargoFuelMath.Resolve(
            [tank, cargo],
            "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"50\"}}",
            balanceProtium: 600,
            installedProtium: 100,
            hullTankCapacity: 99999);
        Assert.Equal(new UInt128(0, 50), installedAboveFill.Fill);
        Assert.Equal(new UInt128(0, 500), installedAboveFill.CargoProtium);

        var noTank = ScannerCargoFuelMath.Resolve(
            [cargo],
            "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"400\"}}",
            balanceProtium: 600,
            installedProtium: 100,
            hullTankCapacity: 50000);
        Assert.True(noTank.HasCargo);
        Assert.False(noTank.HasTank);
        Assert.Equal(UInt128.Zero, noTank.Fill);
        Assert.Equal(new UInt128(0, 500), noTank.CargoProtium);

        var noCargo = ScannerCargoFuelMath.Resolve(
            [tank], null, balanceProtium: 600, installedProtium: 0, hullTankCapacity: 50000);
        Assert.False(noCargo.HasCargo);
        Assert.Equal(UInt128.Zero, noCargo.CargoProtium);

        var noCargoWithTankState = ScannerCargoFuelMath.Resolve(
            [tank],
            "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"10\"}}",
            balanceProtium: 600,
            installedProtium: 0,
            hullTankCapacity: 50000);
        Assert.False(noCargoWithTankState.HasCargo);
        Assert.Equal(new UInt128(0, 10), noCargoWithTankState.Fill);
        Assert.Equal(UInt128.Zero, noCargoWithTankState.CargoProtium);
    }

    [Fact]
    public async Task Pulse_spends_from_cargo_keeps_tank_fill_and_conserves_ledger()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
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
            const string state = "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"500\"}}";
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: Slots((SubstanceLedgers.Protium, 10)),
                    properties: [tank.Id, cargo.Id, fuel.Id],
                    state: state),
            ]);
            var ledger = test.Ledger;
            await EmitPrecursorsAsync(ledger);
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 600);

            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);
            var stacksBefore = await CargoStacksAsync(world, ledger, stats, 10);
            var protiumBefore = Assert.Single(stacksBefore);
            Assert.Equal(SubstanceLedgers.Protium, protiumBefore.Ledger);
            Assert.Equal(new UInt128(0, 100), protiumBefore.Amount);

            var result = await RunPulseAsync(test, world, properties, stats, profile, service, includeLedger: true);
            Assert.Equal(200, StatusOf(result));
            var body = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);
            Assert.Equal("cargo", body.GetProperty("fuelSource").GetString());
            Assert.Equal("100", body.GetProperty("fuelSpent").GetString());
            Assert.Equal("0", body.GetProperty("cargoProtium").GetString());
            Assert.Equal("100", body.GetProperty("energyCostStub").GetString());

            // Бак не тронут: state fuel.tank.fill не изменился, хотя баланс 101 уменьшился.
            var after = await world.GetEntityWithSlotsAsync(10, CancellationToken.None);
            Assert.True(FuelTankFill.TryReadState(after!.State, out var fillAfter, out _));
            Assert.Equal(new UInt128(0, 500), fillAfter);
            Assert.Equal(
                new QuantumMass((UInt128)500),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));
            var stacksAfter = await CargoStacksAsync(world, ledger, stats, 10);
            Assert.Equal(new UInt128(0, 100), CargoBook.Used(stacksAfter));
            Assert.DoesNotContain(stacksAfter, stack => stack.Ledger == SubstanceLedgers.Protium);
            var slagAfter = Assert.Single(stacksAfter);
            Assert.Equal(SubstanceLedgers.Slag, slagAfter.Ledger);
            Assert.Equal(new UInt128(0, 100), slagAfter.Amount);

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);
            var overview = await new PgWorldOverviewProvider(world, Codec, null, ledger).GetOverviewAsync();
            Assert.NotNull(overview.ConservationSummary);
            Assert.True(overview.ConservationSummary!.IsBalanced);

            // Полярия видит трюмный 101 и фактическую цену импульса.
            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;
            var snapshotResult = await PolarRadarEndpoint.HandleAsync(
                http, null, world, new RadarContactQuery(test.ConnectionString),
                new NavigationRepository(test.ConnectionString),
                new AntennaRepository(test.ConnectionString),
                new SignalWaveRepository(test.ConnectionString),
                new RadarEchoRepository(test.ConnectionString),
                null, new TurnStateRepository(test.ConnectionString),
                new RadarOptions(), new RadarTimingOptions(), Codec, stats,
                fuelProfile: profile, ledger: ledger, propertyStore: properties);
            Assert.Equal(200, StatusOf(snapshotResult));
            var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(snapshotResult).Value);
            Assert.True(snapshot.Scanner.HasCargo);
            Assert.True(snapshot.Scanner.HasTank);
            Assert.Equal("0", snapshot.Scanner.CargoProtium);
            Assert.Equal("100", snapshot.Scanner.EffectivePulseFuelCost);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Tank_cargo_protium_is_capped_by_free_balance_above_installed_cells()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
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
                    slots: Slots((SubstanceLedgers.Protium, 100)),
                    properties: [tank.Id, cargo.Id, fuel.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"50\"}}"),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 600);
            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);

            var quote = await service.GetQuoteAsync(10);
            Assert.Equal(new UInt128(0, 50), quote.Fill);
            Assert.Equal(new UInt128(0, 500), quote.CargoProtium);

            var result = await RunPulseAsync(test, world, properties, stats, profile, service, includeLedger: true);
            Assert.Equal(200, StatusOf(result));
            Assert.Equal(
                new QuantumMass((UInt128)500),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));

            var after = await world.GetEntityWithSlotsAsync(10, CancellationToken.None);
            Assert.True(FuelTankFill.TryReadState(after!.State, out var fillAfter, out _));
            Assert.Equal(new UInt128(0, 50), fillAfter);
            var installed = BlueprintValidator.FlattenTotalMaterials(
                BlueprintSerializer.Deserialize(after.SlotsJson)!)
                .GetValueOrDefault(SubstanceLedgers.Protium);
            Assert.True(
                (await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium))).Value
                >= installed);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Chat_message_does_not_require_cargo()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var fuel = properties.Add("Топливо", [SubstanceLedgers.Protium], "fuel", null);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: Slots(), properties: [fuel.Id]),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 500);
            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);

            var result = await RunPulseAsync(
                test, world, properties, stats, profile, service, includeLedger: true,
                kind: "chat_message", message: "привет");
            Assert.Equal(200, StatusOf(result));
            var body = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);
            Assert.False(body.TryGetProperty("fuelSource", out _));
            Assert.Equal(
                new QuantumMass((UInt128)400),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Entity_without_tank_and_with_cargo_protium_is_not_drifting()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var cargo = properties.Add(
                "Трюм", [SubstanceLedgers.Protium], "cargo",
                new Dictionary<string, string> { ["capacity"] = "1000" });
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: Slots(), properties: [cargo.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}"),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 500);
            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(10, 500, 0, 1, CancellationToken.None);
            var antenna = new AntennaRepository(test.ConnectionString);
            await antenna.SetWithUtcAsync(10, "silence", 0, null);
            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;

            var result = await PolarRadarEndpoint.HandleAsync(
                http, null, world, new RadarContactQuery(test.ConnectionString), nav, antenna,
                new SignalWaveRepository(test.ConnectionString),
                new RadarEchoRepository(test.ConnectionString),
                null, new TurnStateRepository(test.ConnectionString),
                new RadarOptions(), new RadarTimingOptions(), Codec, stats,
                fuelProfile: profile, ledger: ledger, propertyStore: properties);
            Assert.Equal(200, StatusOf(result));
            var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
            Assert.True(snapshot.Observer.InTransit);
            Assert.False(snapshot.Observer.IsDrifting);
            Assert.False(snapshot.Scanner.HasTank);
            Assert.True(snapshot.Scanner.HasCargo);
            Assert.Equal("500", snapshot.Scanner.CargoProtium);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Tank_without_ledger_is_not_reported_as_drifting()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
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
                    slots: Slots(), properties: [tank.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}"),
            ]);
            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(10, 500, 0, 1, CancellationToken.None);
            var antenna = new AntennaRepository(test.ConnectionString);
            await antenna.SetWithUtcAsync(10, "silence", 0, null);
            var stats = new ShipStatsProvider(world, null, properties, null);
            var profile = new ShipFuelProfile(world, properties, null, null);
            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;

            var result = await PolarRadarEndpoint.HandleAsync(
                http, null, world, new RadarContactQuery(test.ConnectionString), nav, antenna,
                new SignalWaveRepository(test.ConnectionString),
                new RadarEchoRepository(test.ConnectionString),
                null, new TurnStateRepository(test.ConnectionString),
                new RadarOptions(), new RadarTimingOptions(), Codec, stats,
                fuelProfile: profile, ledger: null, propertyStore: properties);
            Assert.Equal(200, StatusOf(result));
            var snapshot = Assert.IsType<PolarRadarSnapshotDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
            Assert.True(snapshot.Observer.InTransit);
            Assert.True(snapshot.Scanner.HasTank);
            Assert.False(snapshot.Observer.IsDrifting);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Pulse_with_all_protium_in_tank_returns_409_insufficient_cargo_protium()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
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
            const string state = "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"500\"}}";
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: Slots(), properties: [tank.Id, cargo.Id, fuel.Id], state: state),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 500);
            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);

            var result = await RunPulseAsync(test, world, properties, stats, profile, service, includeLedger: true);
            Assert.Equal(409, StatusOf(result));
            var body = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);
            Assert.Equal("insufficient_cargo_protium", body.GetProperty("code").GetString());
            Assert.Equal("100", body.GetProperty("need").GetString());
            Assert.Equal("0", body.GetProperty("available").GetString());
            Assert.Contains("В трюме недостаточно Protium 101", body.GetProperty("error").GetString());
            Assert.Equal(
                new QuantumMass((UInt128)500),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                QuantumMass.Zero,
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));
            var after = await world.GetEntityWithSlotsAsync(10, CancellationToken.None);
            Assert.True(FuelTankFill.TryReadState(after!.State, out var fillAfter, out _));
            Assert.Equal(new UInt128(0, 500), fillAfter);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Entity_with_cargo_without_tank_spends_free_protium_and_keeps_installed_cells()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var cargo = properties.Add(
                "Трюм", [SubstanceLedgers.Protium], "cargo",
                new Dictionary<string, string> { ["capacity"] = "1000" });
            var fuel = properties.Add("Топливо", [SubstanceLedgers.Protium], "fuel", null);
            await world.BulkInsertAsync(
            [
                Entity(30, EntityTemplates.Base, 50, 0, controller: 1001,
                    slots: Slots((SubstanceLedgers.Protium, 100)),
                    properties: [cargo.Id, fuel.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"400\"}}"),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, 30, SubstanceLedgers.Protium, 600);
            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);
            var quote = await service.GetQuoteAsync(30);
            Assert.False(quote.HasTank);
            Assert.True(quote.HasCargo);
            Assert.Equal(UInt128.Zero, quote.Fill);
            Assert.Equal(new UInt128(0, 500), quote.CargoProtium);

            var result = await RunPulseAsync(
                test, world, properties, stats, profile, service, includeLedger: true, entityId: "30");
            Assert.Equal(200, StatusOf(result));
            Assert.Equal(
                new QuantumMass((UInt128)500),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(30), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(30), SubstanceLedgers.Slag)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Entity_without_cargo_returns_409_no_cargo_and_does_not_spend()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var tank = properties.Add(
                "Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "1000" });
            var fuel = properties.Add("Топливо", [SubstanceLedgers.Protium], "fuel", null);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: Slots(), properties: [tank.Id, fuel.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"500\"}}"),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 1000);
            var stats = new ShipStatsProvider(world, null, properties, ledger);
            var profile = new ShipFuelProfile(world, properties, ledger, null);
            var service = new ScannerCargoFuelService(world, properties, ledger, stats, profile);

            var result = await RunPulseAsync(test, world, properties, stats, profile, service, includeLedger: true);
            Assert.Equal(409, StatusOf(result));
            var body = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);
            Assert.Equal("no_cargo", body.GetProperty("code").GetString());
            Assert.Equal("У сущности нет трюма для питания сканера", body.GetProperty("error").GetString());
            Assert.Equal(
                new QuantumMass((UInt128)1000),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Pulse_without_ledger_fails_closed_with_503()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var cargo = properties.Add(
                "Трюм", [SubstanceLedgers.Protium], "cargo",
                new Dictionary<string, string> { ["capacity"] = "1000" });
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: Slots(), properties: [cargo.Id]),
            ]);
            var stats = new ShipStatsProvider(world, null, properties, null);
            var profile = new ShipFuelProfile(world, properties, null, null);
            var service = new ScannerCargoFuelService(world, properties, null, stats, profile);

            var result = await RunPulseAsync(
                test, world, properties, stats, profile, service, includeLedger: false);
            Assert.Equal(503, StatusOf(result));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static GameProperty Property(
        string id,
        string reader,
        IReadOnlyDictionary<string, string>? parameters) => new()
        {
            Id = id,
            Title = reader,
            Substances = [SubstanceLedgers.Protium],
            Reader = reader,
            Parameters = parameters ?? new Dictionary<string, string>(StringComparer.Ordinal),
        };

    private static string Slots(params (LedgerId Ledger, ulong Mass)[] materials)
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

    private static WorldEntityRecord Entity(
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

    private static async Task CreditAsync(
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

    private static async Task EmitPrecursorsAsync(ILedgerService ledger)
    {
        foreach (var precursor in SubstanceLedgers.AllPrecursors)
        {
            await ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, precursor);
            await ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, precursor);
            await ledger.TransferAsync(
                AccountId.From(SystemEntityIds.BigBang, precursor),
                AccountId.From(SystemEntityIds.FreeSpace, precursor),
                new QuantumMass((UInt128)1),
                ledger.NextTransferId());
        }
    }

    private static async Task<IReadOnlyList<CargoStack>> CargoStacksAsync(
        WorldRepository world,
        ILedgerService ledger,
        ShipStatsProvider stats,
        long entityId)
    {
        var record = await world.GetEntityWithSlotsAsync(entityId, CancellationToken.None);
        var node = BlueprintSerializer.Deserialize(record!.SlotsJson);
        var installed = node == null
            ? new Dictionary<LedgerId, UInt128>()
            : BlueprintValidator.FlattenTotalMaterials(node);
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = (await ledger.GetBalanceAsync(
                AccountId.From(new EntityId((ulong)entityId), SubstanceLedgers.Protium))).Value,
            [SubstanceLedgers.Slag] = (await ledger.GetBalanceAsync(
                AccountId.From(new EntityId((ulong)entityId), SubstanceLedgers.Slag))).Value,
        };
        var entityStats = await stats.GetShipStatsAsync(entityId, CancellationToken.None);
        var fill = FuelTankFill.Resolve(
            record.State,
            balances[SubstanceLedgers.Protium],
            installed.GetValueOrDefault(SubstanceLedgers.Protium),
            entityStats.TankCapacity);
        return CargoBook.Stacks(balances, installed, fill);
    }

    private static async Task<IResult> RunPulseAsync(
        PostgresLedgerTestContext test,
        WorldRepository world,
        PropertyFileStore properties,
        ShipStatsProvider stats,
        ShipFuelProfile profile,
        ScannerCargoFuelService service,
        bool includeLedger,
        string? entityId = null,
        string kind = "scan_pulse",
        string message = "")
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        http.Request.Headers["Idempotency-Key"] = "pulse-idem-" + Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        if (includeLedger)
            services.AddSingleton<ILedgerService>(test.Ledger);
        http.RequestServices = services.BuildServiceProvider();
        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(10, "transmit", 0, null);
        if (entityId == "30")
            await antenna.SetWithUtcAsync(30, "transmit", 0, null);
        var request = new PulseRequest
        {
            AngleStart = 0,
            AngleEnd = 360,
            Message = message,
            EntityId = entityId,
        };
        return await SignalEndpoint.LaunchWaveAsync(
            http, request, kind,
            new NavigationRepository(test.ConnectionString),
            antenna,
            new TurnStateRepository(test.ConnectionString),
            new SignalWaveRepository(test.ConnectionString),
            new PlayerEventRepository(test.ConnectionString),
            new RadarOptions(),
            new RadarTimingOptions(),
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

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-scanner-cargo-" + Guid.NewGuid().ToString("N") + ".json");

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;
}
