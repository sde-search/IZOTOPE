using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Navigation;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class NavigationStopTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    private static readonly GlyphCodec Codec = new("nav-stop-test-secret");

    private static readonly HashSet<string> ForbiddenCoordinateFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "x", "y", "originX", "originY", "currentX", "currentY", "targetX", "targetY",
    };

    [Fact]
    public void Convert_idempotency_key_is_stable_and_trimmed()
    {
        Assert.Equal(
            "nav:stop:1001:10:key-1",
            NavigationStopService.ConvertIdempotencyKey(1001, 10, " key-1 "));
    }

    [Fact]
    public async Task Stop_burns_fill_to_slag_and_updates_all_state()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var speed = properties.Add("Скорость", [SubstanceLedgers.Protium], "speed", null);
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "10000" });

            var shipNode = new SlotNode
            {
                BlueprintId = "bp_ship_10",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
                },
            };

            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: BlueprintSerializer.Serialize(shipNode),
                    properties: [speed.Id, tank.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"150\"}}"),
            ]);

            var ledger = test.Ledger;
            var shipEid = new EntityId(10);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Protium, 500);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Slag, 10);

            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(10, 300, 400, 5, CancellationToken.None);

            var turns = new TurnStateRepository(test.ConnectionString);
            await turns.IncrementTurnAsync();
            var events = new PlayerEventRepository(test.ConnectionString);
            var accumulators = new SimulationAccumulatorStore();
            accumulators.Update(10, state =>
            {
                state.DistRemainder = 7;
                state.BurnRemainder = 5;
                state.HarvestRemainder = 42;
                state.HeadingRemX = 3;
                state.HeadingRemY = 4;
                state.WaveRemainder = 9;
            });
            var tracker = new ActiveEntityTracker();
            tracker.Add(10, ActiveFlags.InTransit);
            var realtime = new RealtimeBuffer();
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var fuelProfile = new ShipFuelProfile(world, properties, ledger, null);
            var service = CreateService(
                nav, world, ledger, properties, stats,
                gate: new EntityCommandGate(accumulators),
                accumulators: accumulators,
                tracker: tracker,
                events: events,
                turns: turns,
                realtime: realtime,
                fuelProfile: fuelProfile,
                codec: Codec);

            var result = await service.StopAsync(10, 1001, " idem-1 ", CancellationToken.None);

            Assert.Equal(200, result.StatusCode);
            Assert.Equal(10, result.EntityId);
            Assert.Equal(new UInt128(0, 75), result.FuelBurned);
            Assert.Equal(new UInt128(0, 75), result.SlagProduced);
            Assert.Equal(new UInt128(0, 350), result.CargoProtiumAfter);
            Assert.Equal(new UInt128(0, 75), result.FillAfter);

            var protAcc = AccountId.From(shipEid, SubstanceLedgers.Protium);
            var slagAcc = AccountId.From(shipEid, SubstanceLedgers.Slag);
            Assert.Equal(new QuantumMass((UInt128)425), await ledger.GetBalanceAsync(protAcc));
            Assert.Equal(new QuantumMass((UInt128)85), await ledger.GetBalanceAsync(slagAcc));

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);

            var afterEntity = await world.GetEntityWithSlotsAsync(10);
            Assert.NotNull(afterEntity);
            Assert.True(FuelTankFill.TryReadState(afterEntity!.State, out var fillAfter, out var version));
            Assert.Equal(new UInt128(0, 75), fillAfter);
            Assert.Equal(FuelTankFill.CurrentVersion, version);
            Assert.Contains("\"fill\": \"75\"", afterEntity.State);
            var afterNode = BlueprintSerializer.Deserialize(afterEntity.SlotsJson);
            var installedAfter = BlueprintValidator.FlattenTotalMaterials(afterNode!);
            Assert.Equal(new UInt128(0, 100), installedAfter.GetValueOrDefault(SubstanceLedgers.Protium));

            var status = await nav.GetFullStatusAsync(10);
            Assert.Equal("idle", status!.Mode);

            var acc = accumulators.Get(10);
            Assert.Equal(0, acc.DistRemainder);
            Assert.Equal(0, acc.BurnRemainder);
            Assert.Equal(0, acc.HeadingRemX);
            Assert.Equal(0, acc.HeadingRemY);
            Assert.Equal(42, acc.HarvestRemainder);
            Assert.Equal(9, acc.WaveRemainder);

            Assert.False(tracker.Has(10, ActiveFlags.InTransit));
            Assert.True(tracker.Has(10, ActiveFlags.IdleHarvest));

            var stopEvent = Assert.Single(await events.GetForPlayerAsync(1001), item => item.Kind == "stop");
            Assert.Equal(1, stopEvent.Turn);
            Assert.Contains("50%", stopEvent.Message);
            Assert.Contains("75", stopEvent.Message);
            Assert.Contains("Slag 216", stopEvent.Message);
            Assert.Contains("осталось 75", stopEvent.Message);
            Assert.Contains("курс снят", stopEvent.Message);

            var drained = realtime.Drain();
            var types = drained.Select(item => item.Type).ToList();
            Assert.Contains(RealtimeEventTypes.NavUpdated, types);
            Assert.Contains(RealtimeEventTypes.FuelUpdated, types);
            Assert.Contains(RealtimeEventTypes.CargoDelta, types);
            var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            foreach (var item in drained)
                AssertNoRawCoordinates(JsonSerializer.SerializeToElement(item.Payload, jsonOptions));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Stop_with_balance_below_installed_cell_does_not_go_negative()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "50000" });
            var shipNode = new SlotNode
            {
                BlueprintId = "bp_ship_33720",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 40650)),
                },
            };
            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(33720, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: BlueprintSerializer.Serialize(shipNode),
                    properties: [tank.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"15628\"}}"),
            ]);

            var ledger = test.Ledger;
            var shipEid = new EntityId(33720);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Protium, 15628);

            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(33720, 1000, 1000, 5, CancellationToken.None);
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var service = CreateService(nav, world, ledger, properties, stats, codec: Codec);

            var result = await service.StopAsync(33720, 1001, "below-installed", CancellationToken.None);

            Assert.Equal(200, result.StatusCode);
            Assert.Equal(new UInt128(0, 7814), result.FuelBurned);
            Assert.Equal(new UInt128(0, 7814), result.SlagProduced);
            Assert.Equal(UInt128.Zero, result.CargoProtiumAfter);
            Assert.Equal(new UInt128(0, 7814), result.FillAfter);
            Assert.Equal(
                new QuantumMass((UInt128)7814),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)7814),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Slag)));

            var afterEntity = await world.GetEntityWithSlotsAsync(33720);
            Assert.True(FuelTankFill.TryReadState(afterEntity!.State, out var fill, out var version));
            Assert.Equal(new UInt128(0, 7814), fill);
            Assert.Equal(FuelTankFill.CurrentVersion, version);
            var installedAfter = BlueprintValidator.FlattenTotalMaterials(
                BlueprintSerializer.Deserialize(afterEntity.SlotsJson)!);
            Assert.Equal(new UInt128(0, 40650), installedAfter.GetValueOrDefault(SubstanceLedgers.Protium));

            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Stop_drifting_ship_with_zero_fill_clears_course_without_convert()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var shipNode = new SlotNode
            {
                BlueprintId = "bp_ship_11",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
                },
            };
            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(11, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: BlueprintSerializer.Serialize(shipNode),
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}"),
            ]);

            var ledger = test.Ledger;
            var shipEid = new EntityId(11);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Protium, 100);

            var nav = new NavigationRepository(test.ConnectionString);
            await nav.SetCourseAsync(11, 200, 200, 5, CancellationToken.None);
            var beforeTransfers = await test.CountTransfersAsync();
            var tracker = new ActiveEntityTracker();
            tracker.Add(11, ActiveFlags.InTransit);
            var realtime = new RealtimeBuffer();
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var service = CreateService(
                nav, world, ledger, properties, stats,
                tracker: tracker, realtime: realtime, codec: Codec);

            var result = await service.StopAsync(11, 1001, "drift", CancellationToken.None);

            Assert.Equal(200, result.StatusCode);
            Assert.Equal(UInt128.Zero, result.FuelBurned);
            Assert.Equal(UInt128.Zero, result.SlagProduced);
            Assert.Equal(
                FuelTankFill.CargoProtium(new UInt128(0, 100), UInt128.Zero),
                result.CargoProtiumAfter);
            Assert.Equal(beforeTransfers, await test.CountTransfersAsync());
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass(UInt128.Zero),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Slag)));

            var afterEntity = await world.GetEntityWithSlotsAsync(11);
            Assert.True(FuelTankFill.TryReadState(afterEntity!.State, out var fill, out var version));
            Assert.Equal(UInt128.Zero, fill);
            Assert.Equal(FuelTankFill.CurrentVersion, version);
            Assert.Equal("idle", (await nav.GetFullStatusAsync(11))!.Mode);
            Assert.False(tracker.Has(11, ActiveFlags.InTransit));
            Assert.True(tracker.Has(11, ActiveFlags.IdleHarvest));

            var types = realtime.Drain().Select(item => item.Type).ToList();
            Assert.Contains(RealtimeEventTypes.NavUpdated, types);
            Assert.Contains(RealtimeEventTypes.FuelUpdated, types);
            Assert.DoesNotContain(RealtimeEventTypes.CargoDelta, types);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Stop_idle_ship_returns_409_without_changes()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: "{}", state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"150\"}}"),
            ]);
            var ledger = test.Ledger;
            await CreditAsync(ledger, new EntityId(10), SubstanceLedgers.Protium, 500);
            var nav = new NavigationRepository(test.ConnectionString);
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);
            var service = CreateService(nav, world, ledger, properties, stats, codec: Codec);

            var idle = await service.StopAsync(10, 1001, "idle-key", CancellationToken.None);
            Assert.Equal(409, idle.StatusCode);
            Assert.Equal("not_in_transit", idle.Code);
            Assert.Contains("не находится в пути", idle.Error);
            Assert.Equal(
                new QuantumMass((UInt128)500),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            var unchanged = await world.GetEntityWithSlotsAsync(10);
            Assert.Contains("\"fill\": \"150\"", unchanged!.State);

            var missing = await service.StopAsync(999, 1001, "missing-key", CancellationToken.None);
            Assert.Equal(404, missing.StatusCode);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public async Task Convert_with_same_key_twice_does_not_burn_twice()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var ledger = test.Ledger;
        var protium = SubstanceLedgers.Protium;
        var slag = SubstanceLedgers.Slag;
        var ship = new EntityId(10);
        await CreditAsync(ledger, ship, protium, 500);
        var before = await test.CountTransfersAsync();
        var key = NavigationStopService.ConvertIdempotencyKey(1001, 10, "same-key");

        await ledger.ConvertSubstanceAsync(
            ship, protium, ship, slag, new QuantumMass((UInt128)150), idempotencyKey: key);
        var afterFirst = await test.CountTransfersAsync();
        Assert.True(afterFirst > before);

        await ledger.ConvertSubstanceAsync(
            ship, protium, ship, slag, new QuantumMass((UInt128)150), idempotencyKey: key);

        Assert.Equal(afterFirst, await test.CountTransfersAsync());
        Assert.Equal(
            new QuantumMass((UInt128)350),
            await ledger.GetBalanceAsync(AccountId.From(ship, protium)));
        Assert.Equal(
            new QuantumMass((UInt128)150),
            await ledger.GetBalanceAsync(AccountId.From(ship, slag)));
    }

    [Fact]
    public async Task Endpoint_requires_bearer_and_idempotency_key()
    {
        var noPlayer = new DefaultHttpContext();
        var unauthorized = await NavigationStopEndpoint.HandleAsync(noPlayer, null, null, null);
        Assert.Equal(401, StatusOf(unauthorized));

        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        var noKey = await NavigationStopEndpoint.HandleAsync(http, null, null, null);
        Assert.Equal(400, StatusOf(noKey));

        http.Request.Headers["Idempotency-Key"] = "key-1";
        var noWorld = await NavigationStopEndpoint.HandleAsync(http, null, null, null);
        Assert.Equal(503, StatusOf(noWorld));
    }

    [Fact]
    public async Task Endpoint_returns_expected_statuses_and_no_raw_coordinates()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var properties = new PropertyFileStore(path);
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], "tank",
                new Dictionary<string, string> { ["capacity"] = "10000" });
            var shipNode = new SlotNode
            {
                BlueprintId = "bp_ship_10",
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
                },
            };
            var world = new WorldRepository(test.ConnectionString);
            await world.BulkInsertAsync(
            [
                Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001,
                    slots: BlueprintSerializer.Serialize(shipNode),
                    properties: [tank.Id],
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"150\"}}"),
                Entity(20, EntityTemplates.PlayerShip, 50, 50, controller: 1002, slots: "{}"),
            ]);
            var ledger = test.Ledger;
            var shipEid = new EntityId(10);
            await CreditAsync(ledger, shipEid, SubstanceLedgers.Protium, 500);
            var nav = new NavigationRepository(test.ConnectionString);
            var stats = new ShipStatsProvider(world, properties: properties, ledger: ledger);

            Task<IResult> CallAsync(string? entityId, string idem, NavigationStopService? service)
            {
                var http = new DefaultHttpContext();
                http.Items["Player"] = Player;
                http.Request.Headers["Idempotency-Key"] = idem;
                return NavigationStopEndpoint.HandleAsync(
                    http,
                    entityId == null ? null : new NavigationStopRequest { EntityId = entityId },
                    world,
                    service);
            }

            var full = CreateService(nav, world, ledger, properties, stats, codec: Codec);

            Assert.Equal(400, StatusOf(await CallAsync("abc", "k-bad", full)));
            Assert.Equal(403, StatusOf(await CallAsync("20", "k-foreign", full)));
            Assert.Equal(404, StatusOf(await CallAsync("99", "k-missing", full)));

            var idle = await CallAsync(null, "k-idle", full);
            Assert.Equal(409, StatusOf(idle));
            var idleJson = ValueJson(idle);
            Assert.Equal("not_in_transit", idleJson.GetProperty("code").GetString());
            Assert.Contains("не находится в пути", idleJson.GetProperty("error").GetString());

            await nav.SetCourseAsync(10, 300, 400, 5, CancellationToken.None);
            var noLedger = CreateService(nav, world, null, properties, stats, codec: Codec);
            var unavailable = await NavigationStopEndpoint.HandleAsync(
                MakeHttp("k-503"), null, world, noLedger);
            Assert.Equal(503, StatusOf(unavailable));
            Assert.Contains("Леджер", ValueJson(unavailable).GetProperty("error").GetString());
            Assert.Equal("target", (await nav.GetFullStatusAsync(10))!.Mode);
            Assert.Contains("\"fill\": \"150\"", (await world.GetEntityWithSlotsAsync(10))!.State);

            var ok = await NavigationStopEndpoint.HandleAsync(
                MakeHttp(" k-ok "), null, world, full);
            Assert.Equal(200, StatusOf(ok));
            var json = ValueJson(ok);
            Assert.Equal("10", json.GetProperty("entityId").GetString());
            Assert.Equal("idle", json.GetProperty("mode").GetString());
            Assert.Equal("75", json.GetProperty("fuelBurned").GetString());
            Assert.Equal("75", json.GetProperty("slagProduced").GetString());
            Assert.Equal("75", json.GetProperty("fillAfter").GetString());
            Assert.Equal("350", json.GetProperty("cargoProtiumAfter").GetString());
            AssertNoRawCoordinates(json);
            Assert.Equal("idle", (await nav.GetFullStatusAsync(10))!.Mode);
            Assert.Equal(
                new QuantumMass((UInt128)425),
                await ledger.GetBalanceAsync(AccountId.From(shipEid, SubstanceLedgers.Protium)));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static DefaultHttpContext MakeHttp(string idempotencyKey)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        http.Request.Headers["Idempotency-Key"] = idempotencyKey;
        return http;
    }

    private static NavigationStopService CreateService(
        NavigationRepository nav,
        WorldRepository world,
        ILedgerService? ledger,
        PropertyFileStore properties,
        ShipStatsProvider stats,
        EntityCommandGate? gate = null,
        SimulationAccumulatorStore? accumulators = null,
        ActiveEntityTracker? tracker = null,
        PlayerEventRepository? events = null,
        TurnStateRepository? turns = null,
        IRealtimeBuffer? realtime = null,
        ShipFuelProfile? fuelProfile = null,
        AntennaRepository? antennaRepo = null,
        GlyphCodec? codec = null) =>
        new(nav, world, ledger, properties, stats, gate, accumulators, tracker, events, turns,
            realtime, fuelProfile, antennaRepo, codec);

    private static async Task CreditAsync(
        ILedgerService ledger,
        EntityId entity,
        LedgerId ledgerId,
        ulong amount)
    {
        // ConvertSubstanceAsync проводит цепочку через сейф/чеканку синтеза (3/4).
        await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisVault, SubstanceLedgers.Protium);
        await ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, SubstanceLedgers.Slag);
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
        Path.Combine(Path.GetTempPath(), "izotope-nav-stop-" + Guid.NewGuid().ToString("N") + ".json");

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;

    private static JsonElement ValueJson(IResult result)
    {
        var value = Assert.IsAssignableFrom<IValueHttpResult>(result).Value;
        var json = JsonSerializer.Serialize(value);
        return JsonDocument.Parse(json).RootElement.Clone();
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
