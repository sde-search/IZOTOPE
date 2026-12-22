using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Mechanics;
using Izotope.Server.Features.Mechanics;
using Izotope.Server.Features.Mechanics.Construction;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class ConstructionMechanicTests
{
    private static readonly BlueprintInfo ShipBlueprint = new()
    {
        Id = "bp_ship",
        Name = "Корабль",
        Category = "Ship",
        Cells =
        [
            new BlueprintCellRef(1, new LedgerId(101), new UInt128(0, 600)),
            new BlueprintCellRef(2, new LedgerId(201), new UInt128(0, 400)),
        ],
        Properties = ["prop_speed"],
    };

    private static readonly BlueprintInfo BaseBlueprint = new()
    {
        Id = "bp_base",
        Name = "База",
        Category = "Base",
        Cells = [new BlueprintCellRef(1, new LedgerId(1), new UInt128(0, 1000))],
        Properties = [],
    };

    private static readonly BlueprintInfo HullBlueprint = new()
    {
        Id = "bp_hull",
        Name = "Корпус",
        Category = "Hull",
        Cells = [new BlueprintCellRef(1, new LedgerId(1), new UInt128(0, 1000))],
        Properties = [],
    };

    private static readonly BlueprintInfo StarBlueprint = new()
    {
        Id = "bp_star",
        Name = "Звезда",
        Category = "Star",
        Cells = [new BlueprintCellRef(1, new LedgerId(1), new UInt128(0, 1000))],
        Properties = [],
    };

    [Fact]
    public void Schema_has_select_parameters_and_ledger_map_command()
    {
        var mechanic = new ConstructionMechanic();

        Assert.Contains(mechanic.Parameters, parameter =>
            parameter.Name == "domain"
            && parameter.Kind == MechanicParameterKind.Select
            && parameter.Options.SequenceEqual(["space", "ground"]));
        Assert.Contains(mechanic.Parameters, parameter =>
            parameter.Name == "tick_unit"
            && parameter.Kind == MechanicParameterKind.Select
            && parameter.Options.SequenceEqual(["hour", "day"]));
        Assert.Equal(
            CommandFieldKind.LedgerMap,
            mechanic.CommandSchema.Single(field => field.Name == "components").Kind);

        var registry = new MechanicRegistry([mechanic]);
        Assert.NotNull(registry.Find("construction"));
        Assert.Contains(registry.Describe(), description =>
            description.GetType().GetProperty("key")!.GetValue(description) as string == "construction");
    }

    [Fact]
    public async Task Command_space_builds_ship_and_base()
    {
        var mechanic = new ConstructionMechanic();

        var shipRuntime = Runtime(
            mechanic, Parameters(domain: "space"), "{}",
            blueprints: new FakeBlueprints(ShipBlueprint));
        var shipEffects = await mechanic.ExecuteAsync(
            Command(shipRuntime, ShipBlueprint.Id, Components()));
        Assert.Single(shipEffects.OfType<SetStateEffect>());

        var baseRuntime = Runtime(
            mechanic, Parameters(domain: "space"), "{}",
            blueprints: new FakeBlueprints(BaseBlueprint));
        var baseEffects = await mechanic.ExecuteAsync(
            Command(baseRuntime, BaseBlueprint.Id, "{\"1\":\"1000\"}"));
        Assert.Single(baseEffects.OfType<SetStateEffect>());
    }

    [Fact]
    public async Task Command_space_rejects_non_ship_non_base_categories()
    {
        var mechanic = new ConstructionMechanic();
        foreach (var blueprint in new[] { HullBlueprint, StarBlueprint })
        {
            var runtime = Runtime(
                mechanic, Parameters(domain: "space"), "{}",
                blueprints: new FakeBlueprints(blueprint));
            var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
                mechanic.ExecuteAsync(Command(runtime, blueprint.Id, "{\"1\":\"1000\"}")));
            Assert.Contains("Ship, Base", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Command_ground_builds_base()
    {
        var mechanic = new ConstructionMechanic();
        var world = new FakeWorld(Entity(10, 0, 0), Entity(30, 100, 0));
        var runtime = Runtime(
            mechanic,
            Parameters(domain: "ground", radius: "1000"),
            "{}",
            blueprints: new FakeBlueprints(BaseBlueprint),
            world: world);

        var effects = await mechanic.ExecuteAsync(
            Command(runtime, BaseBlueprint.Id, "{\"1\":\"1000\"}", "30"));

        var state = ConstructionStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Single(state.Orders);
        Assert.Equal(100L, state.Orders[0].X);
        Assert.Equal(30L, state.Orders[0].ParentEntityId);
    }

    [Fact]
    public async Task Command_rejects_missing_components()
    {
        var mechanic = new ConstructionMechanic();
        var world = new FakeWorld(Entity(10, 0, 0))
            .WithBalances(10, (new LedgerId(1), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            Parameters(domain: "space"),
            "{}",
            blueprints: new FakeBlueprints(BaseBlueprint),
            world: world);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, BaseBlueprint.Id, "{\"1\":\"1000\"}")));

        Assert.Contains("Не хватает вещества", error.Message, StringComparison.Ordinal);
        Assert.Contains("нужно 1000, есть 10", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_partial_components()
    {
        var mechanic = new ConstructionMechanic();
        var runtime = Runtime(mechanic, Parameters(), "{}", blueprints: new FakeBlueprints(ShipBlueprint));

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, ShipBlueprint.Id, "{\"101\":\"600\"}")));

        Assert.Contains("минимум", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_when_only_installed_materials_cover_components()
    {
        var mechanic = new ConstructionMechanic();
        var property = Parameters(domain: "space");
        var world = new FakeWorld(Entity(10, 0, 0))
            .WithBalances(10, (new LedgerId(1), new UInt128(0, 1000)));
        var runtime = Runtime(
            mechanic,
            property,
            "{}",
            allProperties: [property],
            cells: [new MaterialFill(new LedgerId(1), new UInt128(0, 1000))],
            blueprints: new FakeBlueprints(BaseBlueprint),
            world: world);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, BaseBlueprint.Id, "{\"1\":\"1000\"}")));

        Assert.Contains("Не хватает вещества", error.Message, StringComparison.Ordinal);
        Assert.Contains("нужно 1000, есть 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_accepts_more_of_the_same_substance()
    {
        var mechanic = new ConstructionMechanic();
        var runtime = Runtime(
            mechanic, Parameters(domain: "space"), "{}",
            blueprints: new FakeBlueprints(BaseBlueprint));

        var effects = await mechanic.ExecuteAsync(
            Command(runtime, BaseBlueprint.Id, "{\"1\":\"1500\"}"));

        var state = ConstructionStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Single(state.Orders);
        Assert.Equal("1500", state.Orders[0].Components["1"]);
        Assert.Equal("1500", state.Orders[0].TotalMass);
    }

    [Fact]
    public async Task Command_rejects_substance_absent_in_blueprint()
    {
        var mechanic = new ConstructionMechanic();
        var runtime = Runtime(
            mechanic, Parameters(domain: "space"), "{}",
            blueprints: new FakeBlueprints(BaseBlueprint));

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, BaseBlueprint.Id, "{\"1\":\"1000\",\"2\":\"1\"}")));

        Assert.Contains("нет в чертеже", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_full_queue()
    {
        var mechanic = new ConstructionMechanic();
        var state = StateWithOrders(count: 3, totalMass: 1000);
        var runtime = Runtime(mechanic, Parameters(), state, blueprints: new FakeBlueprints(ShipBlueprint));

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, ShipBlueprint.Id, Components())));

        Assert.Contains("Очередь", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_ground_target_out_of_radius()
    {
        var mechanic = new ConstructionMechanic();
        var builder = Entity(10, 0, 0);
        var planet = Entity(30, 10_000, 0);
        var world = new FakeWorld(builder, planet);
        var runtime = Runtime(
            mechanic,
            Parameters(domain: "ground", radius: "100"),
            "{}",
            blueprints: new FakeBlueprints(BaseBlueprint),
            world: world);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, BaseBlueprint.Id, "{\"1\":\"1000\"}", "30")));

        Assert.Contains("радиус", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_adds_order_state_event_and_moves_components_to_builder()
    {
        var mechanic = new ConstructionMechanic();
        var world = new FakeWorld(Entity(10, 100, 200), Entity(20, 0, 0));
        var runtime = Runtime(mechanic, Parameters(), "{}", blueprints: new FakeBlueprints(ShipBlueprint), world: world);
        var command = Command(runtime, ShipBlueprint.Id, Components(), source: 20);

        var effects = await mechanic.ExecuteAsync(command);

        var transfers = effects.OfType<TransferEffect>().ToList();
        Assert.Equal(2, transfers.Count);
        Assert.All(transfers, transfer =>
        {
            Assert.Equal(new EntityId(20), transfer.From.GetEntityId());
            Assert.Equal(new EntityId(10), transfer.To.GetEntityId());
        });

        var stateEffect = effects.OfType<SetStateEffect>().Single();
        var state = ConstructionStateJson.Parse(stateEffect.Json);
        Assert.Single(state.Orders);
        Assert.Equal("1000", state.Orders[0].TotalMass);
        Assert.Equal("0", state.Orders[0].Progress);

        var evt = effects.OfType<EmitEventEffect>().Single();
        Assert.Equal("construction", evt.Kind);
        Assert.Contains("принят", evt.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hour_tick_advances_every_tick()
    {
        var mechanic = new ConstructionMechanic();
        var runtime = Runtime(
            mechanic,
            Parameters(rate: "100"),
            StateWithOrders(1, 1000),
            turn: 5,
            blueprints: new FakeBlueprints(ShipBlueprint),
            world: new FakeWorld(Entity(10, 0, 0)));

        var effects = await mechanic.OnTickAsync(runtime);
        var state = ConstructionStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);

        Assert.Equal(100, (int)ConstructionStateJson.MassOf(state.Orders[0].Progress));
        Assert.Equal(5, state.Orders[0].LastTickTurn);
    }

    [Fact]
    public async Task Day_tick_waits_twenty_four_turns()
    {
        var mechanic = new ConstructionMechanic();
        var state = ConstructionStateJson.Parse(StateWithOrders(1, 1000));
        state.Orders[0].LastTickTurn = 5;

        var earlyRuntime = Runtime(
            mechanic,
            Parameters(rate: "100", tickUnit: "day"),
            ConstructionStateJson.Serialize(state),
            turn: 6,
            blueprints: new FakeBlueprints(ShipBlueprint),
            world: new FakeWorld(Entity(10, 0, 0)));
        Assert.Empty(await mechanic.OnTickAsync(earlyRuntime));

        var dueRuntime = Runtime(
            mechanic,
            Parameters(rate: "100", tickUnit: "day"),
            ConstructionStateJson.Serialize(state),
            turn: 29,
            blueprints: new FakeBlueprints(ShipBlueprint),
            world: new FakeWorld(Entity(10, 0, 0)));
        var effects = await mechanic.OnTickAsync(dueRuntime);
        var updated = ConstructionStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Equal(100, (int)ConstructionStateJson.MassOf(updated.Orders[0].Progress));
    }

    [Fact]
    public async Task Speed_and_slow_properties_modify_progress()
    {
        var mechanic = new ConstructionMechanic();
        var speed = Property("construction.speed", [new LedgerId(101)]);
        var slow = Property("construction.slow", [new LedgerId(101)]);
        var cells = new[] { new MaterialFill(new LedgerId(101), new UInt128(0, 1000)) };

        var fast = Runtime(
            mechanic,
            Parameters(rate: "100"),
            StateWithOrders(1, 1000),
            turn: 1,
            allProperties: [speed],
            cells: cells,
            blueprints: new FakeBlueprints(ShipBlueprint),
            world: new FakeWorld(Entity(10, 0, 0)));
        var fastEffects = await mechanic.OnTickAsync(fast);
        var fastState = ConstructionStateJson.Parse(fastEffects.OfType<SetStateEffect>().Single().Json);
        Assert.Equal(200, (int)ConstructionStateJson.MassOf(fastState.Orders[0].Progress));

        var balanced = Runtime(
            mechanic,
            Parameters(rate: "100"),
            StateWithOrders(1, 1000),
            turn: 1,
            allProperties: [speed, slow],
            cells: cells,
            blueprints: new FakeBlueprints(ShipBlueprint),
            world: new FakeWorld(Entity(10, 0, 0)));
        var balancedEffects = await mechanic.OnTickAsync(balanced);
        var balancedState = ConstructionStateJson.Parse(balancedEffects.OfType<SetStateEffect>().Single().Json);
        Assert.Equal(100, (int)ConstructionStateJson.MassOf(balancedState.Orders[0].Progress));
    }

    [Fact]
    public async Task Completion_returns_build_effect_and_clears_order()
    {
        var mechanic = new ConstructionMechanic();
        var runtime = Runtime(
            mechanic,
            Parameters(rate: "1000"),
            StateWithOrders(1, 500),
            turn: 3,
            blueprints: new FakeBlueprints(ShipBlueprint),
            world: new FakeWorld(Entity(10, 123, 456)));

        var effects = await mechanic.OnTickAsync(runtime);

        var build = effects.OfType<BuildEntityEffect>().Single();
        Assert.Equal("bp_ship", build.BlueprintId);
        Assert.Equal("Ship", build.Category);
        Assert.Equal(123, build.X);
        Assert.Equal(456, build.Y);
        Assert.Equal(new UInt128(0, 600), build.Components[101]);
        Assert.Equal(new UInt128(0, 400), build.Components[201]);

        var state = ConstructionStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Empty(state.Orders);
        Assert.Contains(effects.OfType<EmitEventEffect>(), evt => evt.Message.Contains("завершена", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_planner_creates_entity_and_conserving_transfers()
    {
        var effect = new BuildEntityEffect(
            new EntityId(10),
            "bp_ship",
            "Корабль",
            "Ship",
            7,
            8,
            null,
            new Dictionary<uint, UInt128>
            {
                [101] = new UInt128(0, 600),
                [201] = new UInt128(0, 400),
            },
            ["prop_speed"],
            ShipBlueprint.Cells);

        var plan = BuildEntityPlanner.Create(effect, 77);

        Assert.Equal(77, plan.Entity.Id);
        Assert.Equal(EntityTemplates.PlayerShip, plan.Entity.TemplateName);
        Assert.Equal("bp_ship", plan.Entity.BlueprintId);
        Assert.Equal(["prop_speed"], plan.Entity.Properties);
        Assert.Equal(7, plan.Entity.X);
        Assert.Equal(8, plan.Entity.Y);

        var slots = BlueprintSerializer.Deserialize(plan.Entity.SlotsJson);
        Assert.NotNull(slots);
        Assert.Equal(new UInt128(0, 1000), slots!.Materials.Values.Aggregate(
            UInt128.Zero, (sum, fill) => sum + fill.Mass));
        Assert.Equal(
            new UInt128(0, 1000),
            plan.Transfers.Aggregate(UInt128.Zero, (sum, transfer) => sum + transfer.Amount));
    }

    [Fact]
    public void Ledger_map_field_validates_object_keys_and_amounts()
    {
        var mechanic = new ConstructionMechanic();
        var ok = new Dictionary<string, string>
        {
            ["blueprintId"] = "bp_ship",
            ["components"] = "{\"101\":\"600\",\"201\":\"400\"}",
        };
        Assert.Empty(MechanicCommandValidation.Validate(mechanic, ok));

        var badKey = new Dictionary<string, string>(ok) { ["components"] = "{\"abc\":\"1\"}" };
        Assert.Contains(MechanicCommandValidation.Validate(mechanic, badKey),
            error => error.Contains("LedgerId", StringComparison.Ordinal));

        var zero = new Dictionary<string, string>(ok) { ["components"] = "{\"101\":\"0\"}" };
        Assert.Contains(MechanicCommandValidation.Validate(mechanic, zero),
            error => error.Contains("положительное", StringComparison.Ordinal));
    }

    private static GameProperty Parameters(
        string domain = "space",
        string tickUnit = "hour",
        string rate = "100",
        string queue = "3",
        string radius = "5000") =>
        new()
        {
            Id = "prop_construction",
            Title = "Стройка",
            Reader = ConstructionMechanic.KeyName,
            Substances = [new LedgerId(101)],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["domain"] = domain,
                ["tick_unit"] = tickUnit,
                ["rate"] = rate,
                ["queue"] = queue,
                ["radius"] = radius,
            },
        };

    private static GameProperty Property(string reader, IReadOnlyList<LedgerId> substances) =>
        new()
        {
            Id = "prop_" + reader.Replace('.', '_'),
            Title = reader,
            Reader = reader,
            Substances = substances,
        };

    private static MechanicRuntimeContext Runtime(
        ConstructionMechanic mechanic,
        GameProperty property,
        string state,
        long turn = 1,
        IReadOnlyList<GameProperty>? allProperties = null,
        IReadOnlyList<MaterialFill>? cells = null,
        IBlueprintView? blueprints = null,
        FakeWorld? world = null)
    {
        var materials = cells ?? [];
        var properties = allProperties ?? [property];
        return new MechanicRuntimeContext
        {
            Context = new MechanicContext
            {
                Cells = materials,
                TotalMass = materials.Aggregate(UInt128.Zero, (sum, fill) => sum + fill.Mass),
                Properties = properties,
                Parameters = property.Parameters,
                Traits = MaterialTraitRegistry.Default,
                StateJson = state,
            },
            EntityId = new EntityId(10),
            StateJson = state,
            Turn = turn,
            World = world ?? new FakeWorld(Entity(10, 0, 0)),
            AllProperties = properties,
            AllCells = materials,
            Blueprints = blueprints ?? EmptyBlueprintView.Instance,
        };
    }

    private static MechanicCommandContext Command(
        MechanicRuntimeContext runtime,
        string blueprintId,
        string components,
        string? target = null,
        ulong source = 10)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["blueprintId"] = blueprintId,
            ["components"] = components,
        };
        if (target != null)
            fields["targetEntityId"] = target;

        return new MechanicCommandContext
        {
            Runtime = runtime,
            Actor = new EntityId(1001),
            SourceEntity = new EntityId(source),
            Fields = fields,
        };
    }

    private static string Components() => "{\"101\":\"600\",\"201\":\"400\"}";

    private static string StateWithOrders(int count, long totalMass)
    {
        var state = new ConstructionState();
        for (var index = 0; index < count; index++)
        {
            state.Orders.Add(new ConstructionOrder
            {
                Id = "c" + state.NextId++,
                BlueprintId = ShipBlueprint.Id,
                Components = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["101"] = "600",
                    ["201"] = "400",
                },
                TotalMass = totalMass.ToString(),
                Progress = "0",
                X = 0,
                Y = 0,
                LastTickTurn = -1,
            });
        }

        return ConstructionStateJson.Serialize(state);
    }

    private static WorldEntityRecord Entity(long id, long x, long y) => new()
    {
        Id = id,
        TemplateName = EntityTemplates.Planet,
        DisplayName = "P" + id,
        X = x,
        Y = y,
    };

    private sealed class FakeBlueprints : IBlueprintView
    {
        private readonly Dictionary<string, BlueprintInfo> _blueprints;

        public FakeBlueprints(params BlueprintInfo[] blueprints)
        {
            _blueprints = blueprints.ToDictionary(blueprint => blueprint.Id, StringComparer.Ordinal);
        }

        public BlueprintInfo? GetBlueprint(string blueprintId) =>
            _blueprints.GetValueOrDefault(blueprintId);
    }

    private sealed class FakeWorld : IWorldView
    {
        private readonly Dictionary<long, WorldEntityRecord> _entities;
        private readonly Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> _balances = new();

        public FakeWorld(params WorldEntityRecord[] entities)
        {
            _entities = entities.ToDictionary(entity => entity.Id);
        }

        public FakeWorld WithBalances(
            long entityId,
            params (LedgerId Ledger, UInt128 Amount)[] balances)
        {
            _balances[entityId] = balances.ToDictionary(pair => pair.Ledger, pair => pair.Amount);
            return this;
        }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult(_entities.GetValueOrDefault(entityId));

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default)
        {
            if (_balances.TryGetValue(entityId, out var known))
                return Task.FromResult(known);

            var all = SubstanceLedgers.AllSubstances
                .ToDictionary(substance => substance, _ => UInt128.MaxValue);
            return Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(all);
        }
    }
}
