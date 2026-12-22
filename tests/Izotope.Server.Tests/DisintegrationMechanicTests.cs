using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Features.Mechanics.Disintegration;
using Izotope.Server.Features.Mechanics.Objects;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class DisintegrationMechanicTests
{
    private static readonly JsonSerializerOptions JsonCamel = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void Mechanic_is_auto_registered_and_evaluates_rate()
    {
        var path = TempPath();
        try
        {
            var services = new ServiceCollection();
            services.AddSingleton(new PropertyFileStore(path));
            services.AddSingleton(new GlyphCodec("test-glyph-secret"));
            services.AddPropertyMechanics();
            using var provider = services.BuildServiceProvider();

            var registry = provider.GetRequiredService<MechanicRegistry>();
            var mechanic = Assert.IsType<DisintegrationMechanic>(registry.Find("disintegration"));
            Assert.Equal(DisintegrationMechanic.KeyName, mechanic.Key);
            Assert.Equal(4, mechanic.Parameters.Count);
            Assert.Empty(mechanic.ValidateParameters(new Dictionary<string, string>()));
            Assert.NotEmpty(mechanic.ValidateParameters(new Dictionary<string, string>
            {
                ["yield_permille"] = "0",
            }));

            var context = new MechanicContext
            {
                Cells = [],
                TotalMass = UInt128.Zero,
                Properties = [],
                Traits = MaterialTraitRegistry.Default,
                Channel = new PropertyChannel(new UInt128(0, 3), new UInt128(0, 3), 1000),
            };
            var result = mechanic.Evaluate(context);
            Assert.Equal(MechanicResultKind.Number, result.Kind);
            Assert.Equal(3600, result.Value);
            Assert.Equal("квант/ч", result.Unit);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Tick_mounted_module_converts_slag_and_freezes_tank_for_cargo()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var ledger = test.Ledger;
            var cargo = properties.Add("Трюм", [new LedgerId(315)], CargoCapacity.Key,
                new Dictionary<string, string> { ["capacity"] = "50000" });
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], TankCapacity.Key,
                new Dictionary<string, string> { ["capacity"] = "5000" });
            var dis = properties.Add("Расщепление", [new LedgerId(209)], DisintegrationRules.Key,
                new Dictionary<string, string>());

            await world.BulkInsertAsync([
                Entity(10, EntityTemplates.Ship, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1000)),
                    state: "{}",
                    properties: [cargo.Id, tank.Id]),
                Entity(30, EntityTemplates.ShipModule, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(209), 1)),
                    state: "{}",
                    properties: [dis.Id]),
            ]);
            await world.SetParentAndCoordsAsync(30, 10, 0, 0);
            await CreditAsync(ledger, 10, new LedgerId(216), 5000);
            await CreditAsync(ledger, 10, SubstanceLedgers.Protium, 500);
            var state = new DisintegrationState
            {
                Order = new DisintegrationOrder
                {
                    SourceEntityId = 10,
                    Initial = "5000",
                    Remaining = "5000",
                    StartedTurn = 1,
                    LastTickTurn = 1,
                },
            };
            await world.UpdateMechanicStateAsync(
                30, DisintegrationRules.Key, DisintegrationStateJson.Serialize(state));

            var runtime = await BuildRuntimeAsync(world, properties, ledger, 30, turn: 2);
            var effects = await new DisintegrationMechanic(properties).OnTickAsync(runtime);

            var tankEffect = effects.OfType<SetStateEffect>()
                .Single(effect => effect.MechanicKey == FuelTankFill.StateKey);
            Assert.Equal(new EntityId(10), tankEffect.Entity);
            Assert.True(FuelTankFill.TryReadState(
                $"{{\"{FuelTankFill.StateKey}\":{tankEffect.Json}}}",
                out var fill,
                out var version));
            Assert.Equal(new UInt128(0, 500), fill);
            Assert.Equal(FuelTankFill.CurrentVersion, version);

            var convert = Assert.Single(effects.OfType<ConvertSubstanceEffect>());
            Assert.Equal(new EntityId(10), convert.Entity);
            Assert.Equal(new LedgerId(216), convert.From);
            Assert.Equal(new LedgerId(101), convert.To);
            Assert.Equal(new UInt128(0, 960), convert.Amount);
            Assert.Equal(new UInt128(0, 240), convert.EntropyDust);
            Assert.Equal(new UInt128(0, 1200), convert.Amount + convert.EntropyDust);

            var deviceEffect = effects.OfType<SetStateEffect>()
                .Single(effect => effect.MechanicKey == DisintegrationRules.Key);
            var progressed = DisintegrationStateJson.Parse(deviceEffect.Json);
            Assert.Equal("3800", progressed.Order!.Remaining);
            Assert.Equal(2, progressed.Order.LastTickTurn);
            Assert.Null(progressed.Order.PauseReason);

            var executor = new EffectExecutor([new SetStateEffectHandler(), new ConvertSubstanceEffectHandler()]);
            await executor.ExecuteAsync(effects, new EffectContext
            {
                Turn = 2,
                World = world,
                Events = new WorldEventRepository(test.ConnectionString),
                Ledger = ledger,
            });

            var ship = await world.GetEntityWithSlotsAsync(10);
            Assert.True(FuelTankFill.TryReadState(ship!.State, out var storedFill, out var storedVersion));
            Assert.Equal(new UInt128(0, 500), storedFill);
            Assert.Equal(2, storedVersion);
            var balances = await new WorldView(world, ledger).GetBalancesAsync(10);
            Assert.Equal(new UInt128(0, 3800), balances[new LedgerId(216)]);
            Assert.Equal(new UInt128(0, 1460), balances[SubstanceLedgers.Protium]);
            Assert.Equal(new UInt128(0, 960), FuelTankFill.CargoProtium(
                balances[SubstanceLedgers.Protium], storedFill));
            Assert.Equal(new QuantumMass((UInt128)240), await ledger.GetBalanceAsync(
                AccountId.From(SystemEntityIds.EntropySink, new LedgerId(216))));
            var sums = await test.QueryLedgerSumsAsync();
            foreach (var (_, (debits, credits)) in sums)
                Assert.Equal(debits, credits);

            var module = await world.GetEntityWithSlotsAsync(30);
            var stored = DisintegrationStateJson.Parse(
                MechanicContextBuilder.ReadState(module!.State, DisintegrationRules.Key));
            Assert.Equal("3800", stored.Order!.Remaining);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Service_resolves_mounted_device_starts_aggregates_and_stops()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var ledger = test.Ledger;
            var cargo = properties.Add("Трюм", [new LedgerId(315)], CargoCapacity.Key,
                new Dictionary<string, string> { ["capacity"] = "50000" });
            var tank = properties.Add("Бак", [SubstanceLedgers.Protium], TankCapacity.Key,
                new Dictionary<string, string> { ["capacity"] = "5000" });
            var dis = properties.Add("Расщепление", [new LedgerId(209)], DisintegrationRules.Key,
                new Dictionary<string, string>());
            await world.BulkInsertAsync([
                Entity(10, EntityTemplates.Ship, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1000)),
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}",
                    properties: [cargo.Id, tank.Id]),
                Entity(30, EntityTemplates.ShipModule, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(209), 1)),
                    state: "{}",
                    properties: [dis.Id]),
                Entity(11, EntityTemplates.Ship, 0, 100, controller: 1001,
                    slots: Slots((new LedgerId(315), 1000)),
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}",
                    properties: [cargo.Id, tank.Id]),
            ]);
            await world.SetParentAndCoordsAsync(30, 10, 0, 0);
            await CreditAsync(ledger, 10, new LedgerId(216), 49990);
            await CreditAsync(ledger, 11, new LedgerId(216), 49990);
            var tracker = new ActiveEntityTracker();
            var service = Service(test, world, properties, ledger, tracker);

            var status = await service.GetStatusAsync(Player, 10);
            Assert.Equal(200, status.StatusCode);
            Assert.True(status.Status!.HasDevice);
            Assert.Equal("mounted", status.Status.Mode);
            Assert.Equal("30", status.Status.Device!.EntityId);
            Assert.Equal("10", status.Status.Source!.EntityId);
            Assert.Equal("49990", status.Status.Input.Available);
            Assert.Equal("1200", status.Status.RatePerHour);
            Assert.True(status.Status.CanStart);
            Assert.Null(status.Status.Order);

            var started = await service.StartAsync(Player, 10, null, null);
            Assert.Equal(200, started.StatusCode);
            Assert.Equal("49990", started.Status!.Order!.Remaining);
            Assert.Equal("49990", started.Status.Order.Initial);
            Assert.Equal("10", started.Status.Order.SourceEntityId);
            Assert.True(tracker.Has(30, ActiveFlags.Disintegration));
            Assert.Equal(409, (await service.StartAsync(Player, 10, null, null)).StatusCode);
            Assert.Equal("already_started", (await service.StartAsync(Player, 10, null, null)).Code);
            var module = await world.GetEntityWithSlotsAsync(30);
            Assert.NotNull(DisintegrationStateJson.Parse(
                MechanicContextBuilder.ReadState(module!.State, DisintegrationRules.Key)).Order);

            var stopped = await service.StopAsync(Player, 10);
            Assert.Equal(200, stopped.StatusCode);
            Assert.Null(stopped.Status!.Order);
            Assert.False(tracker.Has(30, ActiveFlags.Disintegration));
            var stopAgain = await service.StopAsync(Player, 10);
            Assert.Equal(409, stopAgain.StatusCode);
            Assert.Equal("not_started", stopAgain.Code);

            var foreign = await service.GetStatusAsync(
                new AuthenticatedPlayer { PlayerId = 1002, ShipEntityId = 20 }, 10);
            Assert.Equal(403, foreign.StatusCode);

            var noDevice = await service.GetStatusAsync(Player, 11);
            Assert.Equal(200, noDevice.StatusCode);
            Assert.False(noDevice.Status!.HasDevice);
            Assert.Equal("none", noDevice.Status.Mode);
            Assert.Equal("49990", noDevice.Status.Input.Available);
            Assert.False(noDevice.Status.CanStart);
            Assert.Contains("no_property", noDevice.Status.BlockedReasons);
            var json = JsonSerializer.Serialize(noDevice.Status, JsonCamel);
            foreach (var forbidden in new[] { "\"x\":", "\"y\":", "targetX", "targetY", "originX", "originY" })
                Assert.DoesNotContain(forbidden, json);

            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;
            var result = await DisintegrationEndpoint.HandleStatusAsync(http, "10", service);
            Assert.Equal(200, StatusOf(result));
            var unauth = await DisintegrationEndpoint.HandleStatusAsync(new DefaultHttpContext(), "10", service);
            Assert.Equal(401, StatusOf(unauth));
            var bad = await DisintegrationEndpoint.HandleStatusAsync(http, "abc", service);
            Assert.Equal(400, StatusOf(bad));

            var shipEntity = await world.GetEntityWithSlotsAsync(10) ?? throw new InvalidOperationException();
            var moduleEntity = await world.GetEntityWithSlotsAsync(30) ?? throw new InvalidOperationException();
            var identities = ObjectsEndpoint.Describe(
                [shipEntity],
                1001,
                10,
                properties.Catalog(),
                Codec,
                mountedByParent: new Dictionary<long, IReadOnlyList<WorldEntityRecord>>
                {
                    [10] = [moduleEntity],
                });
            var objectJson = JsonSerializer.Serialize(identities);
            Assert.Contains("disintegration", objectJson);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Stationary_device_pauses_when_source_leaves_radius_and_resumes()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var world = new WorldRepository(test.ConnectionString);
            var properties = new PropertyFileStore(path);
            var ledger = test.Ledger;
            var cargo = properties.Add("Трюм", [new LedgerId(315)], CargoCapacity.Key,
                new Dictionary<string, string> { ["capacity"] = "50000" });
            var dis = properties.Add("Расщепление", [new LedgerId(209)], DisintegrationRules.Key,
                new Dictionary<string, string>());
            await world.BulkInsertAsync([
                Entity(10, EntityTemplates.Ship, 4000, 0, controller: 1001,
                    slots: Slots((new LedgerId(315), 1000)),
                    state: "{\"fuel.tank\":{\"v\":\"2\",\"fill\":\"0\"}}",
                    properties: [cargo.Id]),
                Entity(31, EntityTemplates.ShipModule, 0, 0, controller: 1001,
                    slots: Slots((new LedgerId(209), 1)),
                    state: "{}",
                    properties: [dis.Id]),
            ]);
            await CreditAsync(ledger, 10, new LedgerId(216), 5000);
            var tracker = new ActiveEntityTracker();
            var service = Service(test, world, properties, ledger, tracker);
            var navigation = new NavigationRepository(test.ConnectionString);

            var status = await service.GetStatusAsync(Player, 31);
            Assert.Equal(200, status.StatusCode);
            Assert.Equal("stationary", status.Status!.Mode);
            Assert.Equal("10", status.Status.Source!.EntityId);
            Assert.True(status.Status.CanStart);

            var started = await service.StartAsync(Player, 31, new UInt128(0, 5000), null);
            Assert.Equal(200, started.StatusCode);
            Assert.Equal("10", started.Status!.Order!.SourceEntityId);
            Assert.True(tracker.Has(31, ActiveFlags.Disintegration));

            var turn = await new TurnStateRepository(test.ConnectionString).GetCurrentTurnAsync();
            var tickTurn = turn + 1;
            var runtime = await BuildRuntimeAsync(world, properties, ledger, 31, tickTurn);
            var effects = await new DisintegrationMechanic(properties).OnTickAsync(runtime);
            Assert.Single(effects.OfType<ConvertSubstanceEffect>());
            var executor = new EffectExecutor([new SetStateEffectHandler(), new ConvertSubstanceEffectHandler()]);
            await executor.ExecuteAsync(effects, new EffectContext
            {
                Turn = tickTurn,
                World = world,
                Events = new WorldEventRepository(test.ConnectionString),
                Ledger = ledger,
            });

            await navigation.UpdateShipPositionAsync(10, 6000, 0, false);
            var paused = await service.GetStatusAsync(Player, 31);
            Assert.Equal(200, paused.StatusCode);
            Assert.True(paused.Status!.Paused);
            Assert.Equal("source_out_of_range", paused.Status.PauseReason);
            Assert.Contains("source_out_of_range", paused.Status.BlockedReasons);

            var pauseRuntime = await BuildRuntimeAsync(world, properties, ledger, 31, tickTurn + 1);
            var pauseEffects = await new DisintegrationMechanic(properties).OnTickAsync(pauseRuntime);
            Assert.Empty(pauseEffects.OfType<ConvertSubstanceEffect>());
            var pauseState = pauseEffects.OfType<SetStateEffect>()
                .Single(effect => effect.MechanicKey == DisintegrationRules.Key);
            var pausedOrder = DisintegrationStateJson.Parse(pauseState.Json);
            Assert.Equal("source_out_of_range", pausedOrder.Order!.PauseReason);
            await executor.ExecuteAsync(pauseEffects, new EffectContext
            {
                Turn = tickTurn + 1,
                World = world,
                Events = new WorldEventRepository(test.ConnectionString),
                Ledger = ledger,
            });

            await navigation.UpdateShipPositionAsync(10, 4000, 0, false);
            var resumeRuntime = await BuildRuntimeAsync(world, properties, ledger, 31, tickTurn + 2);
            var resumeEffects = await new DisintegrationMechanic(properties).OnTickAsync(resumeRuntime);
            var resumed = Assert.Single(resumeEffects.OfType<ConvertSubstanceEffect>());
            Assert.Equal(new UInt128(0, 960), resumed.Amount);
            var resumedState = resumeEffects.OfType<SetStateEffect>()
                .Single(effect => effect.MechanicKey == DisintegrationRules.Key);
            Assert.Null(DisintegrationStateJson.Parse(resumedState.Json).Order!.PauseReason);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static DisintegrationService Service(
        PostgresLedgerTestContext test,
        WorldRepository world,
        PropertyFileStore properties,
        ILedgerService ledger,
        ActiveEntityTracker tracker) => new(
        world,
        new EntityCommandGate(),
        ledger,
        properties,
        new WorldView(world, ledger),
        new MechanicRegistry([new DisintegrationMechanic(properties)]),
        null,
        new TurnStateRepository(test.ConnectionString),
        tracker,
        new PlayerEventRepository(test.ConnectionString));

    private static async Task<MechanicRuntimeContext> BuildRuntimeAsync(
        WorldRepository world,
        PropertyFileStore properties,
        ILedgerService ledger,
        long deviceId,
        long turn,
        long dtSeconds = 3600)
    {
        var module = await world.GetEntityWithSlotsAsync(deviceId)
            ?? throw new InvalidOperationException("Устройство не найдено.");
        var catalog = properties.Catalog();
        var property = DisintegrationRules.PropertyWithReader(
            DisintegrationRules.Attached(module, catalog), DisintegrationRules.Key)
            ?? throw new InvalidOperationException("Нет свойства расщепления.");
        var built = MechanicContextBuilder.Build(
            module, property, catalog, Randomizer.Default, (ulong)deviceId);
        return new MechanicRuntimeContext
        {
            Context = built,
            EntityId = new EntityId((ulong)deviceId),
            BlueprintId = module.BlueprintId,
            StateJson = built.StateJson,
            Turn = turn,
            DtSeconds = dtSeconds,
            World = new WorldView(world, ledger),
            AllProperties = built.Properties,
            AllCells = built.Cells,
            Randomizer = Randomizer.Default,
            Seed = (ulong)deviceId,
        };
    }
}
