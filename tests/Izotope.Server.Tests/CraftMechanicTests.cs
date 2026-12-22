using Izotope.Infrastructure.Glyphs;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.DI;
using Izotope.Server.Features.Mechanics.Craft;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Tests;

public class CraftMechanicTests
{
    private static readonly BlueprintInfo TestBlueprint = new()
    {
        Id = "bp_craft",
        Name = "Тестовая база",
        Category = "Base",
        Cells =
        [
            new BlueprintCellRef(1, new LedgerId(201), new UInt128(0, 100)),
            new BlueprintCellRef(2, new LedgerId(209), new UInt128(0, 50)),
        ],
        Properties = ["prop_cargo"],
        Nodes =
        [
            new BlueprintGraphNode { Id = 1, Label = "T2_Fabricator", LedgerId = 201, Mass = new UInt128(0, 100) },
            new BlueprintGraphNode { Id = 2, Label = "T2_Overclock", LedgerId = 209, Mass = new UInt128(0, 50) },
        ],
    };

    private static readonly BlueprintInfo ProtiumBlueprint = new()
    {
        Id = "bp_protium",
        Name = "Протиевый модуль",
        Category = "Base",
        Cells = [new BlueprintCellRef(1, new LedgerId(101), new UInt128(0, 10))],
        Properties = ["prop_cargo"],
        Nodes = [new BlueprintGraphNode { Id = 1, Label = "Protium", LedgerId = 101, Mass = new UInt128(0, 10) }],
    };

    [Fact]
    public void Add_property_mechanics_registers_craft_tiers_and_commands()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new GlyphCodec("test-glyph-secret"));
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();
        var registry = provider.GetRequiredService<MechanicRegistry>();

        Assert.IsType<CraftT1Mechanic>(registry.Find("craft.t1"));
        Assert.IsType<CraftT2Mechanic>(registry.Find("craft.t2"));
        Assert.IsType<CraftT3Mechanic>(registry.Find("craft.t3"));
        Assert.Null(registry.Find("craft"));

        var mechanic = registry.Find("craft.t1")!;
        var command = Assert.IsAssignableFrom<ICommandMechanic>(mechanic);
        var field = Assert.Single(command.CommandSchema);
        Assert.Equal("blueprintId", field.Name);
        Assert.True(field.Required);
        Assert.Equal(CommandFieldKind.Text, field.Kind);

        Assert.Contains(mechanic.Parameters, parameter => parameter.Name == "rate");
        Assert.Contains(mechanic.Parameters, parameter => parameter.Name == "speed_substance");
        Assert.Contains(mechanic.Parameters, parameter => parameter.Name == "fuel_per_hour");

        var described = registry.Describe().ToList();
        Assert.Contains(described, item =>
            (string?)item.GetType().GetProperty("key")!.GetValue(item) == "craft.t1");
        Assert.Contains(described, item =>
            (string?)item.GetType().GetProperty("key")!.GetValue(item) == "craft.t3");
    }

    [Fact]
    public void Evaluate_returns_effective_rate_with_speed_share()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty();
        var cells = new[]
        {
            new MaterialFill(new LedgerId(209), new UInt128(0, 50)),
            new MaterialFill(new LedgerId(201), new UInt128(0, 50)),
        };
        var context = new MechanicContext
        {
            Cells = cells,
            TotalMass = new UInt128(0, 100),
            Properties = [property],
            Parameters = property.Parameters,
            Traits = MaterialTraitRegistry.Default,
            Channel = new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000),
        };

        var result = mechanic.Evaluate(context);

        Assert.Equal(MechanicResultKind.Number, result.Kind);
        Assert.Equal(125, result.Value);
        Assert.Equal(CraftMechanicBase.Unit, result.Unit);
    }

    [Fact]
    public async Task Command_requires_cargo_property()
    {
        var mechanic = new CraftT1Mechanic();
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            allProperties: [CraftProperty()],
            cells: []);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "bp_craft")));

        Assert.Contains("cargo", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_requires_known_blueprint_id()
    {
        var mechanic = new CraftT1Mechanic();
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            cells: [],
            blueprints: new FakeBlueprints(TestBlueprint));

        var empty = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "  ")));
        Assert.Contains("Укажи чертёж", empty.Message, StringComparison.Ordinal);

        var missing = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "bp_missing")));
        Assert.Contains("не найден", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_spends_free_cargo_to_escrow_and_writes_snapshot_state()
    {
        var mechanic = new CraftT1Mechanic();
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(
                10,
                (new LedgerId(201), new UInt128(0, 500)),
                (new LedgerId(209), new UInt128(0, 500)),
                (new LedgerId(315), new UInt128(0, 10)),
                (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            cells: [new MaterialFill(new LedgerId(315), new UInt128(0, 10))],
            blueprints: new FakeBlueprints(TestBlueprint),
            world: world);

        var effects = await mechanic.ExecuteAsync(Command(runtime, TestBlueprint.Id));

        var batch = effects.OfType<TransferBatchEffect>().Single();
        Assert.Equal(2, batch.Transfers.Count);
        Assert.Equal(new LedgerId(201), batch.Transfers[0].Asset);
        Assert.Equal(new UInt128(0, 100), batch.Transfers[0].Amount);
        Assert.Equal(new EntityId(10), batch.Transfers[0].From.GetEntityId());
        Assert.Equal(new LedgerId(201), batch.Transfers[0].From.GetLedgerId());
        Assert.Equal(SystemEntityIds.CraftEscrow, batch.Transfers[0].To.GetEntityId());
        Assert.Equal(new LedgerId(209), batch.Transfers[1].Asset);
        Assert.Equal(new UInt128(0, 50), batch.Transfers[1].Amount);
        Assert.Equal(SystemEntityIds.CraftEscrow, batch.Transfers[1].To.GetEntityId());

        var stateEffect = effects.OfType<SetStateEffect>().Single();
        Assert.Equal("craft.t1", stateEffect.MechanicKey);
        var state = CraftStateJson.Parse(stateEffect.Json);
        Assert.NotNull(state.Order);
        Assert.Equal(2, state.NextOrderNumber);
        Assert.Equal("100", state.Order!.Components["201"]);
        Assert.Equal("50", state.Order.Components["209"]);
        Assert.Equal("150", state.Order.TotalMass);
        Assert.Equal("0", state.Order.Progress);
        Assert.Equal(-1, state.Order.LastTickTurn);
        Assert.Equal(2, state.Order.Cells.Count);
        Assert.Equal("100", state.Order.Cells[0].Mass);

        var evt = effects.OfType<EmitEventEffect>().Single();
        Assert.Equal("craft.t1", evt.Kind);
        Assert.Contains("начато", evt.Message, StringComparison.Ordinal);

        var busyRuntime = Runtime(
            mechanic,
            CraftProperty(),
            stateEffect.Json,
            cells: [],
            blueprints: new FakeBlueprints(TestBlueprint),
            world: world);
        var busy = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(busyRuntime, TestBlueprint.Id)));
        Assert.Contains("занят", busy.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_reports_missing_free_cargo()
    {
        var mechanic = new CraftT1Mechanic();
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(
                10,
                (new LedgerId(201), new UInt128(0, 50)),
                (new LedgerId(209), new UInt128(0, 500)));
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            cells: [],
            blueprints: new FakeBlueprints(TestBlueprint),
            world: world);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, TestBlueprint.Id)));

        Assert.Contains("не хватает вещества", error.Message, StringComparison.Ordinal);
        Assert.Contains("нужно 100, есть 50", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_slag_as_material()
    {
        var mechanic = new CraftT1Mechanic();
        var slagBlueprint = new BlueprintInfo
        {
            Id = "bp_slag",
            Name = "Шлак",
            Category = "Base",
            Cells = [new BlueprintCellRef(1, new LedgerId(216), new UInt128(0, 10))],
            Nodes =
            [
                new BlueprintGraphNode { Id = 1, Label = "Slag", LedgerId = 216, Mass = new UInt128(0, 10) },
            ],
        };
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(216), new UInt128(0, 100)));
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            cells: [],
            blueprints: new FakeBlueprints(slagBlueprint),
            world: world);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, slagBlueprint.Id)));

        Assert.Contains("шлак", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Command_freezes_random_mass_snapshot_and_tick_uses_it()
    {
        var mechanic = new CraftT1Mechanic();
        var randomBlueprint = new BlueprintInfo
        {
            Id = "bp_random",
            Name = "Случайная база",
            Category = "Base",
            Cells =
            [
                new BlueprintCellRef(1, new LedgerId(201), new UInt128(0, 15)),
                new BlueprintCellRef(2, new LedgerId(209), new UInt128(0, 40)),
            ],
            Properties = ["prop_cargo"],
            Nodes =
            [
                new BlueprintGraphNode
                {
                    Id = 1,
                    Label = "a",
                    LedgerId = 201,
                    Mass = UInt128.Zero,
                    RandomMass = new RandomSpec
                    {
                        Rule = "range",
                        Min = new UInt128(0, 10),
                        Max = new UInt128(0, 20),
                    },
                },
                new BlueprintGraphNode
                {
                    Id = 2,
                    Label = "b",
                    LedgerId = 209,
                    Mass = new UInt128(0, 40),
                },
            ],
        };
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(
                10,
                (new LedgerId(201), new UInt128(0, 500)),
                (new LedgerId(209), new UInt128(0, 500)));
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            cells: [],
            blueprints: new FakeBlueprints(randomBlueprint),
            world: world);

        var first = await mechanic.ExecuteAsync(Command(runtime, randomBlueprint.Id));
        var second = await mechanic.ExecuteAsync(Command(runtime, randomBlueprint.Id));

        var firstState = CraftStateJson.Parse(first.OfType<SetStateEffect>().Single().Json);
        var secondState = CraftStateJson.Parse(second.OfType<SetStateEffect>().Single().Json);
        Assert.NotNull(firstState.Order);
        Assert.Equal(firstState.Order!.Cells[0].Mass, secondState.Order!.Cells[0].Mass);
        var frozenMass = CraftStateJson.MassOf(firstState.Order.Cells[0].Mass);
        Assert.InRange(frozenMass, new UInt128(0, 10), new UInt128(0, 20));

        var changedBlueprint = new BlueprintInfo
        {
            Id = randomBlueprint.Id,
            Name = randomBlueprint.Name,
            Category = randomBlueprint.Category,
            Properties = randomBlueprint.Properties,
            Nodes =
            [
                new BlueprintGraphNode
                {
                    Id = 1,
                    Label = "a",
                    LedgerId = 201,
                    Mass = new UInt128(0, 999),
                },
                new BlueprintGraphNode
                {
                    Id = 2,
                    Label = "b",
                    LedgerId = 209,
                    Mass = new UInt128(0, 40),
                },
            ],
        };
        var order = firstState.Order;
        order.Progress = order.TotalMass;
        var tickWorld = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var tickRuntime = Runtime(
            mechanic,
            CraftProperty(fuel: "1"),
            StateWithOrder(order),
            turn: 2,
            allProperties: [CraftProperty(fuel: "1"), CargoProperty(), TankProperty(100)],
            cells: [],
            blueprints: new FakeBlueprints(changedBlueprint),
            world: tickWorld,
            channel: new PropertyChannel(new UInt128(0, 1), new UInt128(0, 1), 1000));

        var tickEffects = await mechanic.OnTickAsync(tickRuntime);
        var build = tickEffects.OfType<BuildEntityEffect>().Single();

        Assert.Equal(frozenMass, build.Components[201]);
        Assert.Equal(new UInt128(0, 40), build.Components[209]);
        Assert.Equal(frozenMass, build.Cells.Single(cell => cell.Id == 1).Mass);
    }

    [Fact]
    public async Task Command_spends_free_protium_on_top_of_installed_tank_cell()
    {
        var mechanic = new CraftT1Mechanic();
        var cells = new[] { new MaterialFill(new LedgerId(101), new UInt128(0, 40650)) };
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 40660)));
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            "{}",
            allProperties: [CraftProperty(), CargoProperty(), TankProperty(50000)],
            cells: cells,
            blueprints: new FakeBlueprints(ProtiumBlueprint),
            world: world);

        var effects = await mechanic.ExecuteAsync(Command(runtime, ProtiumBlueprint.Id));

        var batch = effects.OfType<TransferBatchEffect>().Single();
        var transfer = Assert.Single(batch.Transfers);
        Assert.Equal(new LedgerId(101), transfer.Asset);
        Assert.Equal(new UInt128(0, 10), transfer.Amount);
        Assert.Equal(new EntityId(10), transfer.From.GetEntityId());
        Assert.Equal(SystemEntityIds.CraftEscrow, transfer.To.GetEntityId());
    }

    [Fact]
    public async Task Tick_ship_burns_protium_from_tank_fill_not_installed_cells()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "4", coeff: "500");
        var cells = new[] { new MaterialFill(new LedgerId(101), new UInt128(0, 40650)) };
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 40654)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(Order(totalMass: "1000")),
            turn: 1,
            allProperties: [property, CargoProperty(), TankProperty(50000)],
            cells: cells,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 40650), new UInt128(0, 40650), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        var convert = effects.OfType<ConvertSubstanceEffect>().Single();
        Assert.Equal(new EntityId(10), convert.Entity);
        Assert.Equal(new LedgerId(101), convert.From);
        Assert.Equal(new LedgerId(216), convert.To);
        Assert.Equal(new UInt128(0, 4), convert.Amount);
        Assert.NotEmpty(effects.OfType<SetStateEffect>());
    }

    [Fact]
    public async Task Tick_ship_does_not_burn_when_tank_fill_is_empty()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "4", coeff: "500");
        var cells = new[] { new MaterialFill(new LedgerId(101), new UInt128(0, 1000)) };
        var world = new FakeWorld(Entity(
            10,
            EntityTemplates.PlayerShip,
            100,
            200,
            """{"fuel.tank":{"fill":"0","v":"2"}}"""))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 5000)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(Order(totalMass: "1000")),
            turn: 1,
            allProperties: [property, CargoProperty(), TankProperty(50000)],
            cells: cells,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000));

        var effects = await mechanic.OnTickAsync(runtime);
        Assert.Empty(effects.OfType<ConvertSubstanceEffect>());
    }

    [Fact]
    public async Task Tick_without_order_or_repeated_turn_returns_nothing()
    {
        var mechanic = new CraftT1Mechanic();
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));

        var noOrder = Runtime(mechanic, CraftProperty(), CraftStateJson.Empty, turn: 3, world: world);
        Assert.Empty(await mechanic.OnTickAsync(noOrder));

        var order = Order(lastTickTurn: 5);
        var repeated = Runtime(
            mechanic,
            CraftProperty(),
            StateWithOrder(order),
            turn: 5,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));
        Assert.Empty(await mechanic.OnTickAsync(repeated));
    }

    [Fact]
    public async Task Tick_requires_cargo_property_and_refunds_escrow()
    {
        var mechanic = new CraftT1Mechanic();
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            CraftProperty(),
            StateWithOrder(Order()),
            turn: 1,
            allProperties: [CraftProperty()],
            world: world,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        var batch = effects.OfType<TransferBatchEffect>().Single();
        Assert.Equal(2, batch.Transfers.Count);
        Assert.Equal(new EntityId(10), batch.Transfers[0].To.GetEntityId());
        Assert.Equal(new EntityId(10), batch.Transfers[1].To.GetEntityId());
        Assert.Null(CraftStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json).Order);
        Assert.Contains(effects.OfType<EmitEventEffect>(), evt =>
            evt.Message.Contains("cargo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Tick_ship_burns_protium_from_tank_and_stops_when_tank_has_too_little()
    {
        var mechanic = new CraftT1Mechanic();
        var properties = new[] { CraftProperty(fuel: "4"), CargoProperty(), TankProperty(5) };
        var cells = new[] { new MaterialFill(new LedgerId(201), new UInt128(0, 50)) };

        var richWorld = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var rich = Runtime(
            mechanic,
            properties[0],
            StateWithOrder(Order()),
            turn: 1,
            allProperties: properties,
            cells: cells,
            world: richWorld,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 1000));
        var richEffects = await mechanic.OnTickAsync(rich);
        var convert = richEffects.OfType<ConvertSubstanceEffect>().Single();
        Assert.Equal(new EntityId(10), convert.Entity);
        Assert.Equal(new LedgerId(101), convert.From);
        Assert.Equal(new LedgerId(216), convert.To);
        Assert.Equal(new UInt128(0, 4), convert.Amount);
        Assert.False(string.IsNullOrWhiteSpace(convert.IdempotencyKey));

        var poorWorld = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 3)));
        var poor = Runtime(
            mechanic,
            properties[0],
            StateWithOrder(Order()),
            turn: 1,
            allProperties: properties,
            cells: cells,
            world: poorWorld,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 1000));
        Assert.Empty(await mechanic.OnTickAsync(poor));
    }

    [Fact]
    public async Task Tick_base_burns_protium_from_free_cargo()
    {
        var mechanic = new CraftT1Mechanic();
        var properties = new[] { CraftProperty(fuel: "4"), CargoProperty() };
        var cells = new[] { new MaterialFill(new LedgerId(315), new UInt128(0, 10)) };

        var poorWorld = new FakeWorld(Entity(10, EntityTemplates.Base, 500, 600))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 3)));
        var poor = Runtime(
            mechanic,
            properties[0],
            StateWithOrder(Order()),
            turn: 1,
            allProperties: properties,
            cells: cells,
            world: poorWorld,
            channel: new PropertyChannel(new UInt128(0, 10), new UInt128(0, 10), 1000));
        Assert.Empty(await mechanic.OnTickAsync(poor));

        var richWorld = new FakeWorld(Entity(10, EntityTemplates.Base, 500, 600))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 4)));
        var rich = Runtime(
            mechanic,
            properties[0],
            StateWithOrder(Order()),
            turn: 1,
            allProperties: properties,
            cells: cells,
            world: richWorld,
            channel: new PropertyChannel(new UInt128(0, 10), new UInt128(0, 10), 1000));
        var effects = await mechanic.OnTickAsync(rich);
        var convert = effects.OfType<ConvertSubstanceEffect>().Single();
        Assert.Equal(new UInt128(0, 4), convert.Amount);
    }

    [Fact]
    public async Task Tick_progress_uses_efficiency_and_speed_share_and_skips_fuel_when_zero()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "1", coeff: "500");
        var properties = new[] { property, CargoProperty(), TankProperty(100) };
        var cells = new[]
        {
            new MaterialFill(new LedgerId(209), new UInt128(0, 50)),
            new MaterialFill(new LedgerId(201), new UInt128(0, 50)),
        };
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(Order(totalMass: "1000")),
            turn: 4,
            allProperties: properties,
            cells: cells,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        var state = CraftStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Equal("125", state.Order!.Progress);
        Assert.Equal(4, state.Order.LastTickTurn);
        Assert.Single(effects.OfType<ConvertSubstanceEffect>());

        var freeProperty = CraftProperty(rate: "100", fuel: "0", coeff: "500");
        var freeRuntime = Runtime(
            mechanic,
            freeProperty,
            StateWithOrder(Order(totalMass: "1000")),
            turn: 4,
            allProperties: [freeProperty, CargoProperty(), TankProperty(100)],
            cells: cells,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));
        var freeEffects = await mechanic.OnTickAsync(freeRuntime);
        Assert.Empty(freeEffects.OfType<ConvertSubstanceEffect>());
        var freeState = CraftStateJson.Parse(freeEffects.OfType<SetStateEffect>().Single().Json);
        Assert.Equal("125", freeState.Order!.Progress);
    }

    [Fact]
    public async Task Tick_completes_order_on_ship_at_nearest_free_point_from_escrow_snapshot()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "1000", fuel: "2", coeff: "500");
        var properties = new[] { property, CargoProperty(), TankProperty(100) };
        var cells = new[]
        {
            new MaterialFill(new LedgerId(209), new UInt128(0, 50)),
            new MaterialFill(new LedgerId(201), new UInt128(0, 50)),
        };
        var order = Order(
            totalMass: "100",
            progress: "90",
            components: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["201"] = "60",
                ["209"] = "40",
            },
            cells:
            [
                new CraftOrderCell { Id = 1, LedgerId = 201, Mass = "60" },
                new CraftOrderCell { Id = 2, LedgerId = 209, Mass = "40" },
            ],
            properties: ["prop_cargo"]);
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 2,
            allProperties: properties,
            cells: cells,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        var convert = effects.OfType<ConvertSubstanceEffect>().Single();
        Assert.Equal(new UInt128(0, 2), convert.Amount);
        var build = effects.OfType<BuildEntityEffect>().Single();
        Assert.Equal(SystemEntityIds.CraftEscrow, build.ComponentsFrom);
        Assert.Equal(new EntityId(10), build.Builder);
        Assert.Equal("bp_craft", build.BlueprintId);
        Assert.Equal("Тестовая база", build.DisplayName);
        Assert.Equal("Base", build.Category);
        Assert.Equal(["prop_cargo"], build.Properties);
        Assert.Equal(new UInt128(0, 60), build.Components[201]);
        Assert.Equal(new UInt128(0, 40), build.Components[209]);
        Assert.Equal(2, build.Cells.Count);
        Assert.Equal(60, (int)build.Cells.Single(cell => cell.Id == 1).Mass);
        var expectedPoint = CraftPlacement.NearestFree(100, 200, true, (_, _) => false);
        Assert.Equal(expectedPoint.X, build.X);
        Assert.Equal(expectedPoint.Y, build.Y);
        Assert.Null(build.Parent);

        var state = CraftStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Null(state.Order);
        Assert.Equal(1, state.NextOrderNumber);
        Assert.Contains(effects.OfType<EmitEventEffect>(), evt =>
            evt.Message.Contains("завершено", StringComparison.Ordinal));

        var componentSum = build.Components.Values.Aggregate(UInt128.Zero, (sum, value) => sum + value);
        var cellSum = build.Cells.Aggregate(UInt128.Zero, (sum, cell) => sum + cell.Mass);
        Assert.Equal(new UInt128(0, 100), componentSum);
        Assert.Equal(componentSum, cellSum);
        Assert.Equal(CraftStateJson.MassOf(order.TotalMass), componentSum);
    }

    [Fact]
    public async Task Tick_base_builds_at_station_coordinates_with_parent()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "1000", fuel: "1", coeff: "500");
        var properties = new[] { property, CargoProperty() };
        var order = Order(totalMass: "100", progress: "100", category: "Base");
        var world = new FakeWorld(Entity(10, EntityTemplates.Base, 500, 600))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 2,
            allProperties: properties,
            cells: [new MaterialFill(new LedgerId(201), new UInt128(0, 50))],
            world: world,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 1000));

        var effects = await mechanic.OnTickAsync(runtime);
        var build = effects.OfType<BuildEntityEffect>().Single();

        Assert.Equal(500, build.X);
        Assert.Equal(600, build.Y);
        Assert.Equal(new EntityId(10), build.Parent);
        Assert.Equal(SystemEntityIds.CraftEscrow, build.ComponentsFrom);
    }

    [Fact]
    public async Task Tick_base_planet_result_searches_free_point_when_planet_already_at_station()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "1000", fuel: "1", coeff: "500");
        var properties = new[] { property, CargoProperty() };
        var order = Order(totalMass: "100", progress: "100", category: "Planet");
        var station = Entity(10, EntityTemplates.Base, 500, 600);
        var planet = Entity(20, EntityTemplates.RockyPlanet, 500, 600);
        var world = new FakeWorld(station, planet)
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 2,
            allProperties: properties,
            cells: [],
            world: world,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 1000));

        var effects = await mechanic.OnTickAsync(runtime);
        var build = effects.OfType<BuildEntityEffect>().Single();

        Assert.False(build.X == 500 && build.Y == 600);
        Assert.Null(build.Parent);
        var expected = CraftPlacement.NearestFree(
            500, 600, true,
            (x, y) => planet.X == x && planet.Y == y);
        Assert.Equal(expected.X, build.X);
        Assert.Equal(expected.Y, build.Y);
    }

    [Fact]
    public async Task Tick_resumes_after_fuel_appears_without_losing_progress()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "4", coeff: "500");
        var properties = new[] { property, CargoProperty(), TankProperty(100) };
        var order = Order(totalMass: "1000");
        var cells = new[]
        {
            new MaterialFill(new LedgerId(209), new UInt128(0, 50)),
            new MaterialFill(new LedgerId(201), new UInt128(0, 50)),
        };
        var dryWorld = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 1)));
        var dry = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 1,
            allProperties: properties,
            cells: cells,
            world: dryWorld,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));
        Assert.Empty(await mechanic.OnTickAsync(dry));

        var wetWorld = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var wet = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 1,
            allProperties: properties,
            cells: cells,
            world: wetWorld,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));
        var effects = await mechanic.OnTickAsync(wet);
        var state = CraftStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json);
        Assert.Equal("125", state.Order!.Progress);
    }

    [Fact]
    public async Task Tick_zero_step_does_not_burn_fuel_or_move_progress()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "4", coeff: "500");
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(101), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(Order(totalMass: "1000")),
            turn: 3,
            allProperties: [property, CargoProperty(), TankProperty(100)],
            cells: [new MaterialFill(new LedgerId(201), new UInt128(0, 50))],
            world: world,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 0));

        var effects = await mechanic.OnTickAsync(runtime);

        Assert.Empty(effects.OfType<ConvertSubstanceEffect>());
        Assert.Empty(effects.OfType<SetStateEffect>());
        Assert.Contains(effects.OfType<EmitEventEffect>(), evt =>
            evt.Message.Contains("нулевой шаг", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Tick_progress_saturates_on_overflow_and_completes()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "0", coeff: "500");
        var properties = new[] { property, CargoProperty(), TankProperty(100) };
        var cells = new[]
        {
            new MaterialFill(new LedgerId(209), new UInt128(0, 50)),
            new MaterialFill(new LedgerId(201), new UInt128(0, 50)),
        };
        var order = Order(
            totalMass: "100",
            progress: (UInt128.MaxValue - 10).ToString());
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10);
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 2,
            allProperties: properties,
            cells: cells,
            world: world,
            channel: new PropertyChannel(new UInt128(0, 100), new UInt128(0, 100), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        Assert.Single(effects.OfType<BuildEntityEffect>());
        Assert.Null(CraftStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json).Order);
    }

    [Fact]
    public async Task Tick_full_cargo_stops_without_burning_fuel_and_keeps_order()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "1", coeff: "500");
        var order = Order(totalMass: "1000");
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(
                10,
                (new LedgerId(101), new UInt128(0, 10)),
                (new LedgerId(1), new UInt128(0, 10)));
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 2,
            allProperties: [property, CargoProperty("10"), TankProperty(100)],
            cells: [new MaterialFill(new LedgerId(201), new UInt128(0, 50))],
            world: world,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        Assert.Empty(effects.OfType<ConvertSubstanceEffect>());
        Assert.Empty(effects.OfType<SetStateEffect>());
        Assert.Contains(effects.OfType<EmitEventEffect>(), evt =>
            evt.Message.Contains("трюм полон", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Tick_broken_snapshot_refunds_escrow_and_clears_order()
    {
        var mechanic = new CraftT1Mechanic();
        var property = CraftProperty(rate: "100", fuel: "0", coeff: "500");
        var order = Order(
            totalMass: "100",
            progress: "100",
            cells: [new CraftOrderCell { Id = 1, LedgerId = 201, Mass = "bad" }]);
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10);
        var runtime = Runtime(
            mechanic,
            property,
            StateWithOrder(order),
            turn: 2,
            allProperties: [property, CargoProperty()],
            cells: [new MaterialFill(new LedgerId(201), new UInt128(0, 50))],
            world: world,
            channel: new PropertyChannel(new UInt128(0, 50), new UInt128(0, 50), 1000));

        var effects = await mechanic.OnTickAsync(runtime);

        var batch = effects.OfType<TransferBatchEffect>().Single();
        Assert.Equal(2, batch.Transfers.Count);
        Assert.Equal(SystemEntityIds.CraftEscrow, batch.Transfers[0].From.GetEntityId());
        Assert.Equal(new EntityId(10), batch.Transfers[0].To.GetEntityId());
        Assert.Null(CraftStateJson.Parse(effects.OfType<SetStateEffect>().Single().Json).Order);
        Assert.Contains(effects.OfType<EmitEventEffect>(), evt =>
            evt.Message.Contains("снимок", StringComparison.OrdinalIgnoreCase));
    }

    private static GameProperty CraftProperty(
        int tier = 1,
        string rate = "100",
        string fuel = "1",
        string coeff = "500") =>
        new()
        {
            Id = "prop_craft",
            Title = "Производство",
            Reader = CraftSettings.KeyForTier(tier),
            Substances = [new LedgerId(201), new LedgerId(209)],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["rate"] = rate,
                ["fuel_per_hour"] = fuel,
                ["speed_coefficient_permille"] = coeff,
            },
        };

    private static GameProperty CargoProperty(string capacity = "50000") =>
        new()
        {
            Id = "prop_cargo",
            Title = "Трюм",
            Reader = CargoCapacity.Key,
            Substances = [new LedgerId(315)],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["capacity"] = capacity,
            },
        };

    private static GameProperty TankProperty(long capacity) =>
        new()
        {
            Id = "prop_tank",
            Title = "Бак",
            Reader = TankCapacity.Key,
            Substances = [new LedgerId(105)],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["capacity"] = capacity.ToString(),
            },
        };

    private static MechanicRuntimeContext Runtime(
        CraftMechanicBase mechanic,
        GameProperty property,
        string state,
        long turn = 1,
        IReadOnlyList<GameProperty>? allProperties = null,
        IReadOnlyList<MaterialFill>? cells = null,
        IBlueprintView? blueprints = null,
        FakeWorld? world = null,
        PropertyChannel? channel = null,
        long entityId = 10)
    {
        var materials = cells ?? [];
        var properties = allProperties ?? [property, CargoProperty()];
        var total = materials.Aggregate(UInt128.Zero, (sum, fill) => sum + fill.Mass);
        var defaultChannel = materials.Count == 0
            ? PropertyChannel.Empty
            : new PropertyChannel(total, total, 1000);
        return new MechanicRuntimeContext
        {
            Context = new MechanicContext
            {
                Cells = materials,
                TotalMass = total,
                Properties = properties,
                Parameters = property.Parameters,
                Traits = MaterialTraitRegistry.Default,
                Channel = channel ?? defaultChannel,
                StateJson = state,
                Randomizer = Randomizer.Default,
                Seed = (ulong)entityId,
            },
            EntityId = new EntityId((ulong)entityId),
            StateJson = state,
            Turn = turn,
            World = world ?? new FakeWorld(Entity(entityId, EntityTemplates.PlayerShip, 100, 200)),
            AllProperties = properties,
            AllCells = materials,
            Blueprints = blueprints ?? EmptyBlueprintView.Instance,
            Randomizer = Randomizer.Default,
            Seed = (ulong)entityId,
        };
    }

    private static MechanicCommandContext Command(
        MechanicRuntimeContext runtime,
        string blueprintId) =>
        new()
        {
            Runtime = runtime,
            Actor = new EntityId(1001),
            SourceEntity = runtime.EntityId,
            Fields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["blueprintId"] = blueprintId,
            },
        };

    private static CraftOrder Order(
        string blueprintId = "bp_craft",
        string name = "Тестовая база",
        string category = "Base",
        string totalMass = "100",
        string progress = "0",
        long lastTickTurn = -1,
        Dictionary<string, string>? components = null,
        List<CraftOrderCell>? cells = null,
        List<string>? properties = null) =>
        new()
        {
            BlueprintId = blueprintId,
            BlueprintName = name,
            Category = category,
            Components = components ?? new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["201"] = "60",
                ["209"] = "40",
            },
            Cells = cells ??
            [
                new CraftOrderCell { Id = 1, LedgerId = 201, Mass = "60" },
                new CraftOrderCell { Id = 2, LedgerId = 209, Mass = "40" },
            ],
            Properties = properties ?? ["prop_cargo"],
            TotalMass = totalMass,
            Progress = progress,
            LastTickTurn = lastTickTurn,
        };

    private static string StateWithOrder(CraftOrder order, int nextOrderNumber = 1) =>
        CraftStateJson.Serialize(new CraftState
        {
            Order = order,
            NextOrderNumber = nextOrderNumber,
        });

    private static WorldEntityRecord Entity(
        long id, string template, long x, long y, string state = "{}") => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = template + id,
        X = x,
        Y = y,
        State = state,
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
            long x,
            long y,
            long radius,
            int limit,
            CancellationToken ct = default)
        {
            var result = _entities.Values
                .Where(entity => Math.Abs(entity.X - x) <= radius && Math.Abs(entity.Y - y) <= radius)
                .OrderBy(entity =>
                {
                    var dx = (Int128)entity.X - x;
                    var dy = (Int128)entity.Y - y;
                    return dx * dx + dy * dy;
                })
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<WorldEntityRecord>>(result);
        }

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId,
            CancellationToken ct = default)
        {
            if (_balances.TryGetValue(entityId, out var known))
                return Task.FromResult(known);

            var all = SubstanceLedgers.AllSubstances
                .ToDictionary(substance => substance, _ => UInt128.MaxValue);
            return Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(all);
        }
    }
}
