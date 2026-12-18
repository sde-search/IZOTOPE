using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.DI;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Core.Tests;

public class MiningMechanicTests
{
    private static readonly LedgerId Tier1Substance = new(110);
    private static readonly LedgerId OtherTier1 = new(101);

    [Fact]
    public void Mining_tiers_are_auto_registered_and_old_key_is_gone()
    {
        var services = new ServiceCollection();
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<MechanicRegistry>();
        var preview = provider.GetRequiredService<PropertyMechanics>();

        Assert.IsType<MiningT1Mechanic>(registry.Find("mining.t1"));
        Assert.IsType<MiningT2Mechanic>(registry.Find("mining.t2"));
        Assert.IsType<MiningT3Mechanic>(registry.Find("mining.t3"));
        Assert.Null(registry.Find("mining"));

        Assert.NotNull(preview.Find("mining.t1"));
        Assert.NotNull(preview.Find("mining.t2"));
        Assert.NotNull(preview.Find("mining.t3"));
        Assert.Null(preview.Find("mining"));

        var described = JsonSerializer.Serialize(registry.Describe());
        Assert.Contains("\"key\":\"mining.t1\"", described);
        Assert.Contains("\"key\":\"mining.t2\"", described);
        Assert.Contains("\"key\":\"mining.t3\"", described);
    }

    [Fact]
    public void Mechanic_parameters_and_evaluate_follow_tier()
    {
        var t1 = new MiningT1Mechanic();
        var t2 = new MiningT2Mechanic();
        var t3 = new MiningT3Mechanic();

        Assert.Equal("mining.t1", t1.Key);
        Assert.Equal(1, t1.Tier);
        Assert.Equal("Добыча T1", t1.Title);
        Assert.Equal(7, t1.Parameters.Count);
        Assert.Equal("60", t1.Parameters.Single(p => p.Name == "rate").DefaultValue);
        Assert.Equal("110", t1.Parameters.Single(p => p.Name == "power_substance").DefaultValue);
        Assert.Equal("40", t2.Parameters.Single(p => p.Name == "rate").DefaultValue);
        Assert.Equal("206", t2.Parameters.Single(p => p.Name == "power_substance").DefaultValue);
        Assert.Equal("20", t3.Parameters.Single(p => p.Name == "rate").DefaultValue);
        Assert.Equal("321", t3.Parameters.Single(p => p.Name == "power_substance").DefaultValue);

        Assert.Contains(
            t1.ValidateParameters(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["power_substance"] = "206",
            }),
            error => error.Contains("яруса 1"));
        Assert.Empty(t2.ValidateParameters(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "206",
        }));

        var half = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 500);
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Traits = MaterialTraitRegistry.Default,
            Channel = half,
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["rate"] = "100",
            },
        };

        var result = t1.Evaluate(context);
        Assert.Equal(MechanicResultKind.Number, result.Kind);
        Assert.Equal(50, result.Value);
        Assert.Equal("квант/ч", result.Unit);

        var defaultContext = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Traits = MaterialTraitRegistry.Default,
            Channel = half,
        };
        Assert.Equal(20, t2.Evaluate(defaultContext).Value);
        Assert.Equal(10, t3.Evaluate(defaultContext).Value);
    }

    [Fact]
    public async Task Tick_without_cargo_property_returns_nothing()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var runtime = Runtime(
            [MiningProp(1, ("rate", "100"))],
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_with_empty_channel_or_without_active_property_returns_nothing()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));

        var emptyChannel = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            cells,
            world,
            PropertyChannel.Empty);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(emptyChannel));

        var noActive = Runtime(
            [
                CargoProp(),
                new GameProperty
                {
                    Id = "prop_mining",
                    Title = "Добыча",
                    Reader = "mining.t2",
                    Substances = [Tier1Substance, OtherTier1],
                    Parameters = Parameters(("rate", "100")),
                },
            ],
            cells,
            world);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(noActive));
    }

    [Fact]
    public async Task Tick_without_candidates_returns_nothing()
    {
        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            World([]));

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_skips_itself_and_player_ships()
    {
        var self = Ship(10, 100, 200);
        var otherPlayer = new WorldEntityRecord
        {
            Id = 11,
            TemplateName = EntityTemplates.PlayerShip,
            X = 100,
            Y = 200,
        };
        var otherShip = new WorldEntityRecord
        {
            Id = 12,
            TemplateName = EntityTemplates.Ship,
            X = 100,
            Y = 200,
        };
        var world = new FakeWorld(
            self,
            [self, otherPlayer, otherShip],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [11] = Balances((Tier1Substance, 1000)),
                [12] = Balances((Tier1Substance, 1000)),
            });

        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_mines_planet_only_at_exact_coordinates()
    {
        var onPlanetWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var onPlanet = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            onPlanetWorld);

        var effects = await new MiningT1Mechanic().OnTickAsync(onPlanet);

        var transfer = TransferOf(effects);
        Assert.Equal(AccountId.From(new EntityId(20), OtherTier1), transfer.From);
        Assert.Equal(AccountId.From(new EntityId(10), OtherTier1), transfer.To);
        Assert.Equal(OtherTier1, transfer.Asset);
        Assert.Equal(new UInt128(0, 100), transfer.Amount);

        var offsetWorld = World(
            [Planet(20, 101, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var offset = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            offsetWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(offset));
    }

    [Fact]
    public async Task Tick_mines_star_within_radius_from_power_substance_share()
    {
        // Доля мощности 500‰ → радиус 1 + 9×500/1000 = 5 дней = 5000 ед.
        var cells = new[]
        {
            new MaterialFill(Tier1Substance, new UInt128(0, 500)),
            new MaterialFill(OtherTier1, new UInt128(0, 500)),
        };

        var inReachWorld = World(
            [Star(30, 100, 5200)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var inReach = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            cells,
            inReachWorld);
        var effects = await new MiningT1Mechanic().OnTickAsync(inReach);
        var transfer = TransferOf(effects);
        Assert.Equal(new UInt128(0, 100), transfer.Amount);
        Assert.Equal(5000, inReachWorld.LastRadius);

        var outWorld = World(
            [Star(30, 100, 5201)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var outOfReach = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            cells,
            outWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(outOfReach));
    }

    [Fact]
    public async Task Tick_with_zero_power_share_uses_min_star_radius()
    {
        // Ячеек power_substance (110) нет → доля 0 → минимум 1 день = 1000 ед.
        var cells = new[] { new MaterialFill(OtherTier1, new UInt128(0, 1000)) };

        var minInWorld = World(
            [Star(30, 100, 1200)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var minIn = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            cells,
            minInWorld);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(minIn)).OfType<TransferEffect>());

        var minOutWorld = World(
            [Star(30, 100, 1201)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var minOut = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            cells,
            minOutWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(minOut));
    }

    [Fact]
    public async Task Tick_target_filter_respects_star_planet_and_any()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var starBalances = Targets((30, Balances((OtherTier1, 1000))));
        var planetBalances = Targets((20, Balances((OtherTier1, 1000))));

        var planetOnlyWorld = World([Star(30, 100, 200)], targetBalances: starBalances);
        var planetOnly = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("target", "planet"))),
            cells,
            planetOnlyWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(planetOnly));
        Assert.Equal(0, planetOnlyWorld.LastRadius);

        var starOnlyWorld = World([Planet(20, 100, 200)], targetBalances: planetBalances);
        var starOnly = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("target", "star"))),
            cells,
            starOnlyWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(starOnly));

        var anyPlanetWorld = World([Planet(20, 100, 200)], targetBalances: planetBalances);
        var anyPlanet = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("target", "any"))),
            cells,
            anyPlanetWorld);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(anyPlanet)).OfType<TransferEffect>());

        var anyStarWorld = World([Star(30, 100, 2200)], targetBalances: starBalances);
        var anyStar = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("target", "any"))),
            cells,
            anyStarWorld);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(anyStar)).OfType<TransferEffect>());
    }

    [Fact]
    public async Task Tick_takes_only_substance_of_its_own_tier()
    {
        var tier1Cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var wrongTierWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((new LedgerId(206), 1000)))));
        var wrongTier = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            tier1Cells,
            wrongTierWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(wrongTier));

        var tier2Cells = new[] { new MaterialFill(new LedgerId(206), new UInt128(0, 1000)) };
        var tier2World = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var wrongTier2 = Runtime(
            Props(MiningProp(2, ("rate", "40"))),
            tier2Cells,
            tier2World);
        Assert.Empty(await new MiningT2Mechanic().OnTickAsync(wrongTier2));

        var tier2OkWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((new LedgerId(206), 1000)))));
        var tier2Ok = Runtime(
            Props(MiningProp(2, ("rate", "40"))),
            tier2Cells,
            tier2OkWorld);
        var tier2Effects = await new MiningT2Mechanic().OnTickAsync(tier2Ok);
        var tier2Transfer = TransferOf(tier2Effects);
        Assert.Equal(new LedgerId(206), tier2Transfer.Asset);
        Assert.Equal(new UInt128(0, 40), tier2Transfer.Amount);

        var tier3World = World(
            [Star(30, 100, 200)],
            targetBalances: Targets((30, Balances((new LedgerId(321), 1000)))));
        var tier3Ok = Runtime(
            Props(MiningProp(3, ("rate", "20"))),
            [new MaterialFill(new LedgerId(321), new UInt128(0, 1000))],
            tier3World);
        var tier3Effects = await new MiningT3Mechanic().OnTickAsync(tier3Ok);
        Assert.Equal(
            new LedgerId(321),
            TransferOf(tier3Effects).Asset);
    }

    [Fact]
    public async Task Tick_substance_pick_chooses_lowest_highest_or_richest()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var target = Balances(
            (OtherTier1, 10),
            (new LedgerId(102), 500),
            (Tier1Substance, 500));

        var lowestWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, target)));
        var lowest = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("substance_pick", "lowest"))),
            cells,
            lowestWorld);
        var lowestTransfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(lowest));
        Assert.Equal(new LedgerId(101), lowestTransfer.Asset);
        Assert.Equal(new UInt128(0, 10), lowestTransfer.Amount);

        var highestWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, target)));
        var highest = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("substance_pick", "highest"))),
            cells,
            highestWorld);
        var highestTransfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(highest));
        Assert.Equal(Tier1Substance, highestTransfer.Asset);
        Assert.Equal(new UInt128(0, 100), highestTransfer.Amount);

        var richestWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, target)));
        var richest = Runtime(
            Props(MiningProp(1, ("rate", "100"), ("substance_pick", "richest"))),
            cells,
            richestWorld);
        var richestTransfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(richest));
        Assert.Equal(new LedgerId(102), richestTransfer.Asset);
        Assert.Equal(new UInt128(0, 100), richestTransfer.Amount);
    }

    [Fact]
    public async Task Tick_limits_amount_by_target_balance()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 30)))));
        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var transfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(runtime));
        Assert.Equal(new UInt128(0, 30), transfer.Amount);
    }

    [Fact]
    public async Task Tick_limits_amount_by_free_cargo_and_returns_nothing_when_full()
    {
        var properties = Props(
            MiningProp(1, ("rate", "100")),
            CargoProp("500"));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        var partiallyUsedWorld = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances((new LedgerId(1), 450)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var partial = Runtime(properties, cells, partiallyUsedWorld);
        var partialTransfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(partial));
        Assert.Equal(new UInt128(0, 50), partialTransfer.Amount);

        var fullWorld = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances((new LedgerId(1), 500)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var full = Runtime(properties, cells, fullWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(full));
    }

    [Fact]
    public async Task Tick_with_capacity_500_and_rate_100_transfers_100_then_zero_when_full()
    {
        var properties = Props(
            MiningProp(1, ("rate", "100")),
            CargoProp("500"));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        var emptyWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var first = Runtime(properties, cells, emptyWorld);
        var transfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(first));
        Assert.Equal(new UInt128(0, 100), transfer.Amount);

        var fullWorld = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances((new LedgerId(1), 500)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var second = Runtime(properties, cells, fullWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(second));
    }

    [Fact]
    public async Task Tick_with_empty_target_returns_no_effects_or_entropy()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances())));
        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_returns_single_one_to_one_transfer_without_entropy()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world,
            new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 333));

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        var transfer = TransferOf(effects);
        Assert.Equal(new UInt128(0, 33), transfer.Amount);
        Assert.Equal(OtherTier1, transfer.Asset);
        Assert.Equal(AccountId.From(new EntityId(20), OtherTier1), transfer.From);
        Assert.Equal(AccountId.From(new EntityId(10), OtherTier1), transfer.To);
        Assert.DoesNotContain(effects, effect => effect is EmitEventEffect);
        var state = Assert.IsType<SetStateEffect>(Assert.Single(effects.OfType<SetStateEffect>()));
        Assert.Equal("mining.t1", state.MechanicKey);
        Assert.Contains("\"lastTickTurn\":0", state.Json);
    }

    [Fact]
    public async Task Tick_repeated_same_turn_is_empty_and_next_turn_mines()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var properties = Props(MiningProp(1, ("rate", "100")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        var repeated = Runtime(
            properties, cells, world, turn: 5, state: "{\"lastTickTurn\":5}");
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(repeated));

        var next = Runtime(
            properties, cells, world, turn: 6, state: "{\"lastTickTurn\":5}");
        var effects = await new MiningT1Mechanic().OnTickAsync(next);
        Assert.Equal(new UInt128(0, 100), TransferOf(effects).Amount);
        var state = Assert.IsType<SetStateEffect>(Assert.Single(effects.OfType<SetStateEffect>()));
        Assert.Equal("mining.t1", state.MechanicKey);
        Assert.Contains("\"lastTickTurn\":6", state.Json);
    }

    [Fact]
    public async Task Tick_skips_foreign_controller_and_non_celestial_for_uncontrolled_ship()
    {
        var properties = Props(MiningProp(1, ("rate", "100")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        var foreignPlanet = new WorldEntityRecord
        {
            Id = 20,
            TemplateName = EntityTemplates.RockyPlanet,
            X = 100,
            Y = 200,
            ControllerPlayerId = 1002,
        };
        var uncontrolledShip = Ship(10, 100, 200);
        var foreignWorld = new FakeWorld(
            uncontrolledShip,
            [uncontrolledShip, foreignPlanet],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((OtherTier1, 1000)),
            });
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, foreignWorld)));

        var foreignBase = new WorldEntityRecord
        {
            Id = 21,
            TemplateName = EntityTemplates.Base,
            X = 100,
            Y = 200,
        };
        var baseWorld = new FakeWorld(
            uncontrolledShip,
            [uncontrolledShip, foreignBase],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [21] = Balances((OtherTier1, 1000)),
            });
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, baseWorld)));

        var ownShip = new WorldEntityRecord
        {
            Id = 10,
            TemplateName = EntityTemplates.PlayerShip,
            X = 100,
            Y = 200,
            ControllerPlayerId = 1001,
        };
        var ownPlanet = new WorldEntityRecord
        {
            Id = 22,
            TemplateName = EntityTemplates.RockyPlanet,
            X = 100,
            Y = 200,
            ControllerPlayerId = 1001,
        };
        var ownWorld = new FakeWorld(
            ownShip,
            [ownShip, ownPlanet],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [22] = Balances((OtherTier1, 1000)),
            });
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, ownWorld))).OfType<TransferEffect>());
    }

    private static Dictionary<string, string> Parameters(params (string Key, string Value)[] values) =>
        values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static TransferEffect TransferOf(IReadOnlyList<MechanicEffect> effects) =>
        Assert.Single(effects.OfType<TransferEffect>());

    private static Dictionary<LedgerId, UInt128> Balances(
        params (LedgerId Ledger, ulong Amount)[] values) =>
        values.ToDictionary(
            pair => pair.Ledger,
            pair => new UInt128(0, pair.Amount));

    private static Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> Targets(
        params (long Id, Dictionary<LedgerId, UInt128> Balances)[] values) =>
        values.ToDictionary(
            pair => pair.Id,
            pair => (IReadOnlyDictionary<LedgerId, UInt128>)pair.Balances);

    private static GameProperty CargoProp(string capacity = "1000") =>
        new()
        {
            Id = "prop_cargo",
            Title = "Трюм",
            Reader = "cargo",
            Substances = [new LedgerId(1)],
            Parameters = Parameters(("capacity", capacity)),
        };

    private static GameProperty MiningProp(
        int tier,
        params (string Key, string Value)[] parameters) =>
        new()
        {
            Id = "prop_mining",
            Title = "Добыча",
            Reader = MiningSettings.KeyForTier(tier),
            Substances = [Tier1Substance, OtherTier1],
            Parameters = Parameters(parameters),
        };

    private static IReadOnlyList<GameProperty> Props(params GameProperty[] properties) =>
        properties.Any(property =>
            PropertyRules.NormalizeKey(property.Reader) == CargoCapacity.Key)
            ? properties
            : [CargoProp(), .. properties];

    private static WorldEntityRecord Ship(long id, long x, long y) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.PlayerShip,
            X = x,
            Y = y,
        };

    private static WorldEntityRecord Planet(long id, long x, long y) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.RockyPlanet,
            X = x,
            Y = y,
        };

    private static WorldEntityRecord Star(long id, long x, long y) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.Star,
            X = x,
            Y = y,
        };

    private static FakeWorld World(
        IReadOnlyList<WorldEntityRecord> nearby,
        IReadOnlyDictionary<LedgerId, UInt128>? shipBalances = null,
        IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>? targetBalances = null,
        WorldEntityRecord? ship = null)
    {
        ship ??= Ship(10, 100, 200);
        var balances = new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
        {
            [ship.Id] = shipBalances ?? new Dictionary<LedgerId, UInt128>(),
        };
        if (targetBalances != null)
        {
            foreach (var (id, value) in targetBalances)
                balances[id] = value;
        }

        return new FakeWorld(ship, nearby, balances);
    }

    private static MechanicRuntimeContext Runtime(
        IReadOnlyList<GameProperty> properties,
        IReadOnlyList<MaterialFill> cells,
        FakeWorld world,
        PropertyChannel? channel = null,
        long turn = 0,
        string state = "{}")
    {
        var active = properties.FirstOrDefault(property =>
            PropertyRules.NormalizeKey(property.Reader).StartsWith("mining.", StringComparison.Ordinal));
        var context = new MechanicContext
        {
            Cells = cells,
            TotalMass = cells.Aggregate(UInt128.Zero, (sum, cell) => sum + cell.Mass),
            Properties = properties,
            Parameters = active?.Parameters ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Traits = MaterialTraitRegistry.Default,
            Channel = channel ?? new PropertyChannel(
                new UInt128(0, 1000),
                new UInt128(0, 1000),
                1000),
            StateJson = state,
            Randomizer = Randomizer.Default,
            Seed = 0,
        };

        return new MechanicRuntimeContext
        {
            Context = context,
            EntityId = new EntityId((ulong)world.Ship.Id),
            StateJson = state,
            Turn = turn,
            World = world,
            AllProperties = properties,
            AllCells = cells,
            Randomizer = Randomizer.Default,
            Seed = 0,
        };
    }

    private sealed class FakeWorld : IWorldView
    {
        public FakeWorld(
            WorldEntityRecord ship,
            IReadOnlyList<WorldEntityRecord> nearby,
            IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> balances)
        {
            Ship = ship;
            Nearby = nearby;
            Balances = balances;
        }

        public WorldEntityRecord Ship { get; }
        public IReadOnlyList<WorldEntityRecord> Nearby { get; }
        public IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> Balances { get; }
        public long? LastRadius { get; private set; }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult<WorldEntityRecord?>(entityId == Ship.Id ? Ship : null);

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x,
            long y,
            long radius,
            int limit,
            CancellationToken ct = default)
        {
            LastRadius = radius;
            return Task.FromResult(Nearby);
        }

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId,
            CancellationToken ct = default) =>
            Task.FromResult(
                Balances.TryGetValue(entityId, out var value)
                    ? value
                    : (IReadOnlyDictionary<LedgerId, UInt128>)new Dictionary<LedgerId, UInt128>());
    }
}
