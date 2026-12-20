using Izotope.Infrastructure.Glyphs;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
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
        services.AddSingleton(new GlyphCodec("test-glyph-secret"));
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
        Assert.Equal("10", t1.Parameters.Single(p => p.Name == "rate").DefaultValue);
        Assert.Equal("110", t1.Parameters.Single(p => p.Name == "power_substance").DefaultValue);
        Assert.Equal("50", t2.Parameters.Single(p => p.Name == "rate").DefaultValue);
        Assert.Equal("206", t2.Parameters.Single(p => p.Name == "power_substance").DefaultValue);
        Assert.Equal("100", t3.Parameters.Single(p => p.Name == "rate").DefaultValue);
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
        Assert.Equal(25, t2.Evaluate(defaultContext).Value);
        Assert.Equal(50, t3.Evaluate(defaultContext).Value);
    }

    [Fact]
    public void MiningStateJson_parse_is_tolerant_and_round_trips()
    {
        Assert.Equal(MiningState.Initial, MiningStateJson.Parse(null));
        Assert.Equal(MiningState.Initial, MiningStateJson.Parse("not json"));
        Assert.Equal(MiningState.Initial, MiningStateJson.Parse("{\"progress\":\"bad\"}"));
        Assert.Equal(new MiningState(5, UInt128.Zero), MiningStateJson.Parse("{\"lastTickTurn\":5}"));
        Assert.Equal(
            new MiningState(7, new UInt128(0, 123)),
            MiningStateJson.Parse("{\"lastTickTurn\":7,\"progress\":\"123\"}"));
        Assert.Equal(
            new MiningState(-1, new UInt128(0, 500_000)),
            MiningStateJson.Parse("{\"lastTickTurn\":\"oops\",\"progress\":\"1500000\"}"));

        var serialized = MiningStateJson.Serialize(9, new UInt128(0, 42));
        Assert.Equal("{\"lastTickTurn\":9,\"progress\":\"42\"}", serialized);
        Assert.Equal(new MiningState(9, new UInt128(0, 42)), MiningStateJson.Parse(serialized));

        var disabled = MiningStateJson.Parse(
            "{\"lastTickTurn\":1,\"progress\":\"5\",\"enabled\":false}");
        Assert.Equal(new MiningState(1, new UInt128(0, 5), false), disabled);
        Assert.False(disabled.Enabled);
        var disabledJson = MiningStateJson.Serialize(disabled);
        Assert.Equal(
            "{\"lastTickTurn\":1,\"progress\":\"5\",\"enabled\":false}", disabledJson);
        Assert.Equal(disabled, MiningStateJson.Parse(disabledJson));

        var enabledJson = MiningStateJson.Serialize(new MiningState(3, new UInt128(0, 7), true));
        Assert.Equal("{\"lastTickTurn\":3,\"progress\":\"7\"}", enabledJson);
        Assert.DoesNotContain("enabled", enabledJson);
        Assert.True(MiningStateJson.Parse("{\"lastTickTurn\":2}").Enabled);
        Assert.Null(MiningStateJson.Parse("{\"lastTickTurn\":2}").SelectedSubstance);

        var selected = MiningStateJson.Parse(
            "{\"lastTickTurn\":4,\"progress\":\"5\",\"selectedSubstance\":101}");
        Assert.Equal(new MiningState(4, new UInt128(0, 5), true, 101), selected);
        Assert.Equal(
            206u,
            MiningStateJson.Parse("{\"selectedSubstance\":\"206\"}").SelectedSubstance);
        var selectedJson = MiningStateJson.Serialize(selected);
        Assert.Contains("\"selectedSubstance\":101", selectedJson);
        Assert.Equal(selected, MiningStateJson.Parse(selectedJson));
    }

    [Fact]
    public async Task Tick_without_cargo_and_without_owner_returns_nothing()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_without_cargo_sends_to_owner_ship_account_without_limit()
    {
        var ship = Ship(10, 100, 200, controller: 1001);
        var target = Planet(20, 100, 200);
        var world = new FakeWorld(
            ship,
            [ship, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((OtherTier1, 1000)),
            },
            new Dictionary<long, long> { [1001] = 99 });
        var runtime = Runtime(
            Props(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));

        Assert.Equal(AccountId.From(new EntityId(20), OtherTier1), transfer.From);
        Assert.Equal(AccountId.From(new EntityId(99), OtherTier1), transfer.To);
        Assert.Equal(OtherTier1, transfer.Asset);
        Assert.Equal(new UInt128(0, 100), transfer.Amount);
    }

    [Fact]
    public async Task Tick_with_empty_channel_or_without_active_property_returns_nothing()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));

        var emptyChannel = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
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
            WithCargo(MiningProp(1, ("rate", "100"))),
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
            ControllerPlayerId = 1001,
        };
        var otherShip = new WorldEntityRecord
        {
            Id = 12,
            TemplateName = EntityTemplates.Ship,
            X = 100,
            Y = 200,
            ControllerPlayerId = 1001,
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
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_mines_planet_from_distance_with_linear_factor()
    {
        var onPlanetWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var onPlanet = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            onPlanetWorld);

        var effects = await new MiningT1Mechanic().OnTickAsync(onPlanet);

        var transfer = TransferOf(effects);
        Assert.Equal(AccountId.From(new EntityId(20), OtherTier1), transfer.From);
        Assert.Equal(AccountId.From(new EntityId(10), OtherTier1), transfer.To);
        Assert.Equal(OtherTier1, transfer.Asset);
        Assert.Equal(new UInt128(0, 100), transfer.Amount);

        // Радиус T1 по умолчанию 1 день = 1000 ед.; d=1 → factor=999 → 99 квантов и остаток 900000.
        var offsetWorld = World(
            [Planet(20, 101, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var offset = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            offsetWorld);
        var offsetEffects = await new MiningT1Mechanic().OnTickAsync(offset);
        Assert.Equal(new UInt128(0, 99), TransferOf(offsetEffects).Amount);
        var offsetState = Assert.IsType<SetStateEffect>(
            Assert.Single(offsetEffects.OfType<SetStateEffect>()));
        Assert.Contains("\"progress\":\"900000\"", offsetState.Json);
    }

    [Fact]
    public async Task Tick_mines_planet_and_star_with_linear_distance_factor()
    {
        var properties = WithCargo(MiningProp(
            1,
            ("rate", "100"),
            ("min_radius_days", "1"),
            ("max_radius_days", "10")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        // share=1000 → радиус 10 дней = 10000 ед.; d=5000 → factor=500 → 50 квантов.
        var planetWorld = World(
            [Planet(20, 100, 5200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var planet = Runtime(properties, cells, planetWorld);
        Assert.Equal(new UInt128(0, 50), TransferOf(
            await new MiningT1Mechanic().OnTickAsync(planet)).Amount);

        var planetBoundaryWorld = World(
            [Planet(20, 100, 10200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var planetBoundary = Runtime(properties, cells, planetBoundaryWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(planetBoundary));

        var starWorld = World(
            [Star(30, 100, 5200)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var star = Runtime(properties, cells, starWorld);
        Assert.Equal(new UInt128(0, 50), TransferOf(
            await new MiningT1Mechanic().OnTickAsync(star)).Amount);

        var starFarWorld = World(
            [Star(30, 100, 10201)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var starFar = Runtime(properties, cells, starFarWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(starFar));
    }

    [Fact]
    public async Task Tick_mines_star_within_radius_from_power_substance_share()
    {
        // Доля мощности 500‰ → радиус 1 + 9×500/1000 = 5 дней = 5000 ед.
        var properties = WithCargo(MiningProp(
            1,
            ("rate", "100"),
            ("min_radius_days", "1"),
            ("max_radius_days", "10")));
        var cells = new[]
        {
            new MaterialFill(Tier1Substance, new UInt128(0, 500)),
            new MaterialFill(OtherTier1, new UInt128(0, 500)),
        };

        var inReachWorld = World(
            [Star(30, 100, 3200)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var inReach = Runtime(properties, cells, inReachWorld);
        var effects = await new MiningT1Mechanic().OnTickAsync(inReach);
        var transfer = TransferOf(effects);
        Assert.Equal(new UInt128(0, 40), transfer.Amount);
        Assert.Equal(5000, inReachWorld.LastRadius);

        var boundaryWorld = World(
            [Star(30, 100, 5200)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var boundary = Runtime(properties, cells, boundaryWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(boundary));

        var outWorld = World(
            [Star(30, 100, 5300)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var outOfReach = Runtime(properties, cells, outWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(outOfReach));
    }

    [Fact]
    public async Task Tick_with_zero_power_share_uses_min_radius()
    {
        // Ячеек power_substance (110) нет → доля 0 → минимум 1 день = 1000 ед.
        var cells = new[] { new MaterialFill(OtherTier1, new UInt128(0, 1000)) };

        var minInWorld = World(
            [Star(30, 100, 600)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var minIn = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            cells,
            minInWorld);
        Assert.Equal(new UInt128(0, 60), TransferOf(
            await new MiningT1Mechanic().OnTickAsync(minIn)).Amount);

        var minOutWorld = World(
            [Star(30, 100, 1200)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var minOut = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            cells,
            minOutWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(minOut));

        // Явные min=2, max=10 дней при доле 0 → радиус 2 дня = 2000 ед.
        var explicitWorld = World(
            [Star(30, 100, 1700)],
            targetBalances: Targets((30, Balances((OtherTier1, 1000)))));
        var explicitMin = Runtime(
            WithCargo(MiningProp(
                1,
                ("rate", "100"),
                ("min_radius_days", "2"),
                ("max_radius_days", "10"))),
            cells,
            explicitWorld);
        Assert.Equal(new UInt128(0, 25), TransferOf(
            await new MiningT1Mechanic().OnTickAsync(explicitMin)).Amount);
    }

    [Fact]
    public async Task Tick_target_filter_respects_star_planet_and_any()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var starBalances = Targets((30, Balances((OtherTier1, 1000))));
        var planetBalances = Targets((20, Balances((OtherTier1, 1000))));

        var planetOnlyWorld = World([Star(30, 100, 200)], targetBalances: starBalances);
        var planetOnly = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"), ("target", "planet"))),
            cells,
            planetOnlyWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(planetOnly));
        Assert.Equal(1000, planetOnlyWorld.LastRadius);

        var starOnlyWorld = World([Planet(20, 100, 200)], targetBalances: planetBalances);
        var starOnly = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"), ("target", "star"))),
            cells,
            starOnlyWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(starOnly));

        var anyPlanetWorld = World([Planet(20, 100, 200)], targetBalances: planetBalances);
        var anyPlanet = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"), ("target", "any"))),
            cells,
            anyPlanetWorld);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(anyPlanet)).OfType<TransferEffect>());

        var anyStarWorld = World([Star(30, 100, 600)], targetBalances: starBalances);
        var anyStar = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"), ("target", "any"))),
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
            WithCargo(MiningProp(1, ("rate", "100"))),
            tier1Cells,
            wrongTierWorld);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(wrongTier));

        var tier2Cells = new[] { new MaterialFill(new LedgerId(206), new UInt128(0, 1000)) };
        var tier2World = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var wrongTier2 = Runtime(
            WithCargo(MiningProp(2, ("rate", "40"))),
            tier2Cells,
            tier2World);
        Assert.Empty(await new MiningT2Mechanic().OnTickAsync(wrongTier2));

        var tier2OkWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((new LedgerId(206), 1000)))));
        var tier2Ok = Runtime(
            WithCargo(MiningProp(2, ("rate", "40"))),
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
            WithCargo(MiningProp(3, ("rate", "20"))),
            [new MaterialFill(new LedgerId(321), new UInt128(0, 1000))],
            tier3World);
        var tier3Effects = await new MiningT3Mechanic().OnTickAsync(tier3Ok);
        Assert.Equal(
            new LedgerId(321),
            TransferOf(tier3Effects).Asset);
    }

    [Fact]
    public async Task Tick_mines_selected_substance_and_ignores_substance_pick()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var target = Balances(
            (OtherTier1, 10),
            (new LedgerId(102), 500),
            (Tier1Substance, 500));

        foreach (var pick in new[] { "lowest", "highest", "richest" })
        {
            var world = World(
                [Planet(20, 100, 200)],
                targetBalances: Targets((20, target)));
            var runtime = Runtime(
                WithCargo(MiningProp(1, ("rate", "100"), ("substance_pick", pick))),
                cells,
                world,
                selectedSubstance: 102);

            var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));
            Assert.Equal(new LedgerId(102), transfer.Asset);
            Assert.Equal(new UInt128(0, 100), transfer.Amount);
        }

        var noSelectionWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, target)));
        var noSelection = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            cells,
            noSelectionWorld,
            withSelection: false);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(noSelection));

        var foreignWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, target)));
        var foreign = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            cells,
            foreignWorld,
            selectedSubstance: 206);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(foreign));

        var slagWorld = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((SubstanceLedgers.Slag, 1000)))));
        var slag = Runtime(
            WithCargo(MiningProp(2, ("rate", "100"))),
            [new MaterialFill(new LedgerId(206), new UInt128(0, 1000))],
            slagWorld,
            selectedSubstance: 216);
        Assert.Empty(await new MiningT2Mechanic().OnTickAsync(slag));
    }

    [Fact]
    public async Task Tick_two_miners_mine_same_target_independently()
    {
        var target = Planet(20, 100, 300);
        var targetBalances = Balances((OtherTier1, 1000), (new LedgerId(206), 1000));
        var shipA = Ship(10, 100, 200, controller: 1001);
        var shipB = Ship(11, 100, 200, controller: 1002);
        var worldA = new FakeWorld(
            shipA,
            [shipA, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = targetBalances,
            });
        var worldB = new FakeWorld(
            shipB,
            [shipB, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [11] = Balances(),
                [20] = targetBalances,
            });

        var effectsA = await new MiningT1Mechanic().OnTickAsync(Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            worldA,
            selectedSubstance: 101));
        var effectsB = await new MiningT2Mechanic().OnTickAsync(Runtime(
            WithCargo(MiningProp(2, ("rate", "50"))),
            [new MaterialFill(new LedgerId(206), new UInt128(0, 1000))],
            worldB,
            selectedSubstance: 206));

        var transferA = TransferOf(effectsA);
        Assert.Equal(AccountId.From(new EntityId(20), OtherTier1), transferA.From);
        Assert.Equal(AccountId.From(new EntityId(10), OtherTier1), transferA.To);
        var transferB = TransferOf(effectsB);
        Assert.Equal(AccountId.From(new EntityId(20), new LedgerId(206)), transferB.From);
        Assert.Equal(AccountId.From(new EntityId(11), new LedgerId(206)), transferB.To);
    }

    [Fact]
    public async Task Tick_limits_amount_by_target_balance()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 30)))));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var transfer = TransferOf(
            await new MiningT1Mechanic().OnTickAsync(runtime));
        Assert.Equal(new UInt128(0, 30), transfer.Amount);
    }

    [Fact]
    public async Task Tick_limits_amount_by_free_cargo_and_returns_nothing_when_full()
    {
        var properties = WithCargo(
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
        var properties = WithCargo(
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
    public async Task Tick_with_full_cargo_or_out_of_range_freezes_progress()
    {
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var state = "{\"lastTickTurn\":4,\"progress\":\"500000\"}";

        var fullWorld = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances((new LedgerId(1), 500)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var full = Runtime(
            WithCargo(MiningProp(1, ("rate", "100")), CargoProp("500")),
            cells,
            fullWorld,
            turn: 5,
            state: state);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(full));

        var farWorld = World(
            [Planet(20, 100, 1200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var far = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            cells,
            farWorld,
            turn: 5,
            state: state);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(far));
    }

    [Fact]
    public async Task Tick_empty_planet_target_is_deleted_and_marks_turn()
    {
        var emptyBalances = SubstanceLedgers.AllSubstances.ToDictionary(
            ledger => ledger,
            _ => UInt128.Zero);
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, emptyBalances)));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world,
            turn: 5);

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Equal(2, effects.Count);
        Assert.DoesNotContain(effects, effect => effect is TransferEffect);
        var state = Assert.IsType<SetStateEffect>(effects[0]);
        Assert.Contains("\"lastTickTurn\":5", state.Json);
        Assert.Contains("\"progress\":\"0\"", state.Json);
        var delete = Assert.IsType<DeleteEntityEffect>(effects[^1]);
        Assert.Equal(new EntityId(20), delete.Entity);
    }

    [Fact]
    public async Task Tick_returns_single_one_to_one_transfer_without_entropy()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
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
        Assert.Contains("\"progress\":\"300000\"", state.Json);
    }

    [Fact]
    public async Task Tick_accumulates_fractional_progress_before_whole_quantum()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var properties = WithCargo(MiningProp(1, ("rate", "1")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var channel = new PropertyChannel(
            new UInt128(0, 1000), new UInt128(0, 1000), 333);
        // numerator = 1 × 333 × 1000 = 333000 → 333000/1000000 кванта за тик.
        var state1 = await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, world, channel, turn: 0, state: "{}"));
        Assert.Empty(state1.OfType<TransferEffect>());
        var stateEffect1 = Assert.IsType<SetStateEffect>(Assert.Single(state1));
        Assert.Contains("\"lastTickTurn\":0", stateEffect1.Json);
        Assert.Contains("\"progress\":\"333000\"", stateEffect1.Json);

        var state2 = await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, world, channel, turn: 1, state: stateEffect1.Json));
        Assert.Empty(state2.OfType<TransferEffect>());
        var stateEffect2 = Assert.IsType<SetStateEffect>(Assert.Single(state2));
        Assert.Contains("\"progress\":\"666000\"", stateEffect2.Json);

        var state3 = await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, world, channel, turn: 2, state: stateEffect2.Json));
        Assert.Empty(state3.OfType<TransferEffect>());
        var stateEffect3 = Assert.IsType<SetStateEffect>(Assert.Single(state3));
        Assert.Contains("\"progress\":\"999000\"", stateEffect3.Json);

        var effects4 = await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, world, channel, turn: 3, state: stateEffect3.Json));
        Assert.Equal(new UInt128(0, 1), TransferOf(effects4).Amount);
        var stateEffect4 = Assert.IsType<SetStateEffect>(Assert.Single(effects4.OfType<SetStateEffect>()));
        Assert.Contains("\"lastTickTurn\":3", stateEffect4.Json);
        Assert.Contains("\"progress\":\"332000\"", stateEffect4.Json);

        var repeated = await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, world, channel, turn: 3, state: stateEffect4.Json));
        Assert.Empty(repeated);
    }

    [Fact]
    public async Task Tick_repeated_same_turn_is_empty_and_next_turn_mines()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var properties = WithCargo(MiningProp(1, ("rate", "100")));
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
        Assert.Contains("\"progress\":\"0\"", state.Json);
    }

    [Fact]
    public async Task Tick_is_empty_when_mining_is_disabled()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var properties = WithCargo(MiningProp(1, ("rate", "100")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        var runtime = Runtime(
            properties,
            cells,
            world,
            turn: 5,
            state: "{\"lastTickTurn\":-1,\"progress\":\"0\",\"enabled\":false}");

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_deletes_target_when_all_balances_become_zero()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 30)))));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Single(effects.OfType<TransferEffect>());
        var delete = Assert.IsType<DeleteEntityEffect>(effects[^1]);
        Assert.Equal(new EntityId(20), delete.Entity);
    }

    [Fact]
    public async Task Tick_keeps_target_when_other_substance_remains()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 30), (Tier1Substance, 5)))));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Equal(new UInt128(0, 30), TransferOf(effects).Amount);
        Assert.DoesNotContain(effects, effect => effect is DeleteEntityEffect);
    }

    [Fact]
    public async Task Tick_falls_through_to_next_target_with_selected_substance()
    {
        var nearStar = Star(30, 100, 300);
        var farPlanet = Planet(21, 100, 600);
        var world = new FakeWorld(
            Ship(10, 100, 200),
            [farPlanet, nearStar],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [30] = Balances((SubstanceLedgers.Anchor, 1000)),
                [21] = Balances((OtherTier1, 1000)),
            });
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        // Ближайшая звезда без T1 пропущена: добываем с дальней планеты (d=400 → factor 600).
        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));
        Assert.Equal(AccountId.From(new EntityId(21), OtherTier1), transfer.From);
        Assert.Equal(new UInt128(0, 60), transfer.Amount);
    }

    [Fact]
    public async Task Tick_deletes_empty_nearest_target_and_mines_next()
    {
        var near = Planet(20, 100, 300);
        var far = Planet(21, 100, 600);
        var world = new FakeWorld(
            Ship(10, 100, 200),
            [far, near],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((OtherTier1, 0)),
                [21] = Balances((OtherTier1, 1000)),
            });
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        var transfer = TransferOf(effects);
        Assert.Equal(AccountId.From(new EntityId(21), OtherTier1), transfer.From);
        Assert.Equal(new UInt128(0, 60), transfer.Amount);
        var delete = Assert.IsType<DeleteEntityEffect>(effects[^1]);
        Assert.Equal(new EntityId(20), delete.Entity);
    }

    [Fact]
    public async Task Tick_returns_empty_when_no_target_has_selected_substance()
    {
        var world = World(
            [Planet(20, 100, 300)],
            targetBalances: Targets((20, Balances((new LedgerId(206), 1000)))));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_tie_on_distance_picks_smaller_id()
    {
        var larger = Planet(21, 100, 300);
        var smaller = Planet(20, 100, 100);
        var world = new FakeWorld(
            Ship(10, 100, 200),
            [larger, smaller],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((OtherTier1, 1000)),
                [21] = Balances((OtherTier1, 1000)),
            });
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));
        Assert.Equal(AccountId.From(new EntityId(20), OtherTier1), transfer.From);
    }

    [Fact]
    public async Task Tick_allows_own_and_foreign_celestials_but_rejects_foreign_structures_and_ships()
    {
        var properties = WithCargo(MiningProp(1, ("rate", "100")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };

        static FakeWorld Build(
            WorldEntityRecord miner,
            WorldEntityRecord target,
            long minerId,
            long targetId) =>
            new(
                miner,
                [miner, target],
                new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
                {
                    [minerId] = new Dictionary<LedgerId, UInt128>(),
                    [targetId] = new Dictionary<LedgerId, UInt128>
                    {
                        [new LedgerId(101)] = new UInt128(0, 1000),
                    },
                });

        var foreignPlanetWorld = Build(
            Ship(10, 100, 200, controller: 1001),
            Planet(20, 100, 200, controller: 1002),
            10,
            20);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, foreignPlanetWorld))).OfType<TransferEffect>());

        var foreignStarWorld = Build(
            Ship(10, 100, 200, controller: 1001),
            Star(30, 100, 200, controller: 1002),
            10,
            30);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, foreignStarWorld))).OfType<TransferEffect>());

        var ownPlanetWorld = Build(
            Ship(10, 100, 200, controller: 1001),
            Planet(20, 100, 200, controller: 1001),
            10,
            20);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, ownPlanetWorld))).OfType<TransferEffect>());

        var foreignBaseWorld = Build(
            Ship(10, 100, 200, controller: 1001),
            BaseEntity(40, 100, 200, controller: 1002),
            10,
            40);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, foreignBaseWorld)));

        var ownBaseWorld = Build(
            Ship(10, 100, 200, controller: 1001),
            BaseEntity(41, 100, 200, controller: 1001),
            10,
            41);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, ownBaseWorld))).OfType<TransferEffect>());

        var neutralBaseWorld = Build(
            Ship(10, 100, 200, controller: 1001),
            BaseEntity(42, 100, 200),
            10,
            42);
        Assert.Single((await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, neutralBaseWorld))).OfType<TransferEffect>());

        var uncontrolledWorld = Build(
            Ship(10, 100, 200),
            BaseEntity(43, 100, 200, controller: 1002),
            10,
            43);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, uncontrolledWorld)));
    }

    [Fact]
    public async Task Default_world_view_selects_nearest_by_distance_squared_then_id()
    {
        var world = new DefaultTargetWorld(
        [
            new WorldEntityRecord
            {
                Id = 5,
                TemplateName = EntityTemplates.PlayerShip,
                X = 0,
                Y = 1,
                ControllerPlayerId = 1001,
            },
            new WorldEntityRecord
            {
                Id = 6,
                TemplateName = EntityTemplates.Base,
                X = 0,
                Y = 2,
                ControllerPlayerId = 1002,
            },
            new WorldEntityRecord
            {
                Id = 20,
                TemplateName = EntityTemplates.RockyPlanet,
                X = 2,
                Y = 2,
            },
            new WorldEntityRecord
            {
                Id = 21,
                TemplateName = EntityTemplates.RockyPlanet,
                X = 1,
                Y = 2,
            },
            new WorldEntityRecord
            {
                Id = 22,
                TemplateName = EntityTemplates.RockyPlanet,
                X = 2,
                Y = 1,
            },
        ]);

        IWorldView worldView = world;
        var target = await worldView.FindNearestAllowedTargetAsync(10, 0, 0, 100, "any", 1001);

        Assert.NotNull(target);
        Assert.Equal(21, target!.Id);
    }

    [Fact]
    public async Task Tick_picks_nearest_by_distance_squared_even_with_larger_id()
    {
        var world = new FakeWorld(
            Ship(10, 0, 0, controller: 1001),
            [Planet(20, 2, 2), Planet(21, 1, 2)],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((OtherTier1, 1000)),
                [21] = Balances((OtherTier1, 1000)),
            });
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));

        Assert.Equal(AccountId.From(new EntityId(21), OtherTier1), transfer.From);
        Assert.Equal(new UInt128(0, 99), transfer.Amount);
    }

    [Fact]
    public async Task Tick_finds_allowed_target_beyond_256_disallowed_candidates()
    {
        var nearby = new List<WorldEntityRecord>();
        for (var i = 1L; i <= 300; i++)
            nearby.Add(BaseEntity(1000 + i, i, 0, controller: 1002));
        var planet = Planet(400, 500, 0);
        nearby.Add(planet);
        var world = new FakeWorld(
            Ship(10, 0, 0, controller: 1001),
            nearby,
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [400] = Balances((OtherTier1, 1000)),
            });
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));

        Assert.Equal(AccountId.From(new EntityId(400), OtherTier1), transfer.From);
        Assert.Equal(new UInt128(0, 50), transfer.Amount);
    }

    [Fact]
    public async Task Tick_empty_base_with_properties_is_not_deleted()
    {
        var target = new WorldEntityRecord
        {
            Id = 40,
            TemplateName = EntityTemplates.Base,
            DisplayName = "База 40",
            X = 100,
            Y = 200,
            ControllerPlayerId = null,
            Properties = ["prop_any"],
        };
        var world = new FakeWorld(
            Ship(10, 100, 200, controller: 1001),
            [target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [40] = Balances(),
            });
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_does_not_delete_star_or_planet_with_properties_or_children()
    {
        var planetWithProps = new WorldEntityRecord
        {
            Id = 20,
            TemplateName = EntityTemplates.RockyPlanet,
            DisplayName = "Планета 20",
            X = 100,
            Y = 200,
            Properties = ["prop_any"],
        };
        var planetWorld = new FakeWorld(
            Ship(10, 100, 200, controller: 1001),
            [planetWithProps],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances(),
            });
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            planetWorld)));

        var starWithProps = new WorldEntityRecord
        {
            Id = 30,
            TemplateName = EntityTemplates.Star,
            DisplayName = "Звезда 30",
            X = 100,
            Y = 200,
            Properties = ["prop_any"],
        };
        var starWorld = new FakeWorld(
            Ship(10, 100, 200, controller: 1001),
            [starWithProps],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [30] = Balances(),
            });
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            starWorld)));

        var planetWithChild = Planet(20, 100, 200);
        var childWorld = new FakeWorld(
            Ship(10, 100, 200, controller: 1001),
            [planetWithChild],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances(),
            });
        childWorld.Children.Add(20);
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            childWorld)));
    }

    [Fact]
    public async Task Tick_deletes_target_when_full_58_balances_are_exhausted()
    {
        var balances = SubstanceLedgers.AllSubstances.ToDictionary(
            ledger => ledger,
            ledger => ledger == SubstanceLedgers.Protium
                ? new UInt128(0, 30)
                : UInt128.Zero);
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, balances)));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Equal(new UInt128(0, 30), TransferOf(effects).Amount);
        var delete = Assert.IsType<DeleteEntityEffect>(effects[^1]);
        Assert.Equal(new EntityId(20), delete.Entity);
    }

    [Fact]
    public async Task Tick_keeps_target_when_full_58_balances_have_other_nonzero()
    {
        var balances = SubstanceLedgers.AllSubstances.ToDictionary(
            ledger => ledger,
            ledger => ledger == SubstanceLedgers.Protium
                ? new UInt128(0, 30)
                : ledger == SubstanceLedgers.Aqua
                    ? new UInt128(0, 1)
                    : UInt128.Zero);
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, balances)));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world);

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Equal(new UInt128(0, 30), TransferOf(effects).Amount);
        Assert.DoesNotContain(effects, effect => effect is DeleteEntityEffect);
    }

    [Fact]
    public async Task Tick_keeps_ship_protium_reserve_in_tank_out_of_free_cargo()
    {
        var properties = WithCargo(
            TankProp("300"),
            MiningProp(1, ("rate", "400")));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 500)) };
        var world = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances(
                (SubstanceLedgers.Protium, 250),
                (SubstanceLedgers.Aqua, 600)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var runtime = Runtime(properties, cells, world);

        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));

        Assert.Equal(new UInt128(0, 400), transfer.Amount);
    }

    [Fact]
    public async Task Tick_partial_mining_keeps_target_and_progress_remainder()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((OtherTier1, 30), (SubstanceLedgers.Aqua, 5)))));
        var runtime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            world,
            turn: 5,
            state: "{\"lastTickTurn\":4,\"progress\":\"500000\"}");

        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Equal(new UInt128(0, 30), TransferOf(effects).Amount);
        Assert.DoesNotContain(effects, effect => effect is DeleteEntityEffect);
        var state = Assert.IsType<SetStateEffect>(
            Assert.Single(effects.OfType<SetStateEffect>()));
        Assert.Contains("\"lastTickTurn\":5", state.Json);
        Assert.Contains("\"progress\":\"500000\"", state.Json);
    }

    [Fact]
    public async Task Tick_partial_mining_by_cargo_limit_keeps_target_and_progress()
    {
        var properties = WithCargo(
            MiningProp(1, ("rate", "100")),
            CargoProp("100"));
        var cells = new[] { new MaterialFill(Tier1Substance, new UInt128(0, 1000)) };
        var partialWorld = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances((new LedgerId(1), 50)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        var runtime = Runtime(
            properties,
            cells,
            partialWorld,
            turn: 3,
            state: "{\"lastTickTurn\":2,\"progress\":\"500000\"}");

        // planned=100, но свободно в трюме 50: обрезаем до 50, недополученные 50 не возвращаются
        // в прогресс (намеренная «несостоявшаяся добыча»); остаток округления 500000 сохранён.
        var effects = await new MiningT1Mechanic().OnTickAsync(runtime);

        Assert.Equal(new UInt128(0, 50), TransferOf(effects).Amount);
        Assert.DoesNotContain(effects, effect => effect is DeleteEntityEffect);
        var state = Assert.IsType<SetStateEffect>(
            Assert.Single(effects.OfType<SetStateEffect>()));
        Assert.Contains("\"lastTickTurn\":3", state.Json);
        Assert.Contains("\"progress\":\"500000\"", state.Json);

        var fullWorld = World(
            [Planet(20, 100, 200)],
            shipBalances: Balances((new LedgerId(1), 100)),
            targetBalances: Targets((20, Balances((OtherTier1, 1000)))));
        Assert.Empty(await new MiningT1Mechanic().OnTickAsync(
            Runtime(properties, cells, fullWorld)));
    }

    [Fact]
    public async Task Tick_tier2_does_not_mine_slag()
    {
        var world = World(
            [Planet(20, 100, 200)],
            targetBalances: Targets((20, Balances((SubstanceLedgers.Slag, 1000)))));
        var runtime = Runtime(
            WithCargo(MiningProp(2, ("rate", "40"), ("power_substance", "206"))),
            [new MaterialFill(new LedgerId(206), new UInt128(0, 1000))],
            world);

        Assert.Empty(await new MiningT2Mechanic().OnTickAsync(runtime));
    }

    [Fact]
    public async Task Tick_deletes_neutral_empty_structure_but_not_own_base()
    {
        var neutral = new WorldEntityRecord
        {
            Id = 42,
            TemplateName = EntityTemplates.Base,
            DisplayName = "База 42",
            X = 100,
            Y = 200,
            ControllerPlayerId = null,
        };
        var neutralWorld = new FakeWorld(
            Ship(10, 100, 200, controller: 1001),
            [neutral],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [42] = Balances((OtherTier1, 30)),
            });
        var neutralRuntime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            neutralWorld);

        var neutralEffects = await new MiningT1Mechanic().OnTickAsync(neutralRuntime);
        Assert.Equal(new UInt128(0, 30), TransferOf(neutralEffects).Amount);
        var delete = Assert.IsType<DeleteEntityEffect>(neutralEffects[^1]);
        Assert.Equal(new EntityId(42), delete.Entity);

        var own = new WorldEntityRecord
        {
            Id = 41,
            TemplateName = EntityTemplates.Base,
            DisplayName = "База 41",
            X = 100,
            Y = 200,
            ControllerPlayerId = 1001,
        };
        var ownWorld = new FakeWorld(
            Ship(10, 100, 200, controller: 1001),
            [own],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [41] = Balances((OtherTier1, 30)),
            });
        var ownRuntime = Runtime(
            WithCargo(MiningProp(1, ("rate", "100"))),
            [new MaterialFill(Tier1Substance, new UInt128(0, 1000))],
            ownWorld);

        var ownEffects = await new MiningT1Mechanic().OnTickAsync(ownRuntime);
        Assert.Equal(new UInt128(0, 30), TransferOf(ownEffects).Amount);
        Assert.DoesNotContain(ownEffects, effect => effect is DeleteEntityEffect);
    }

    [Fact]
    public async Task Tick_uses_channel_computed_from_blueprint_cells()
    {
        var cargo = CargoProp("1000");
        var mining = new GameProperty
        {
            Id = "prop_mining",
            Title = "Добыча",
            Reader = MiningSettings.KeyForTier(1),
            Substances = [SubstanceLedgers.Protium],
            Parameters = Parameters(("rate", "100")),
        };
        var slots = BlueprintSerializer.Serialize(new SlotNode
        {
            BlueprintId = "bp_test",
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["n1"] = new MaterialFill(new LedgerId(206), new UInt128(0, 1000)),
            },
        });
        var entity = new WorldEntityRecord
        {
            Id = 10,
            TemplateName = EntityTemplates.PlayerShip,
            DisplayName = "Корабль 10",
            X = 100,
            Y = 200,
            SlotsJson = slots,
            Properties = [cargo.Id, mining.Id],
            ControllerPlayerId = 1001,
        };
        var catalog = new Dictionary<string, GameProperty>(StringComparer.Ordinal)
        {
            [cargo.Id] = cargo,
            [mining.Id] = mining,
        };
        var context = MechanicContextBuilder.Build(
            entity, mining, catalog, Randomizer.Default, 10);
        Assert.Equal(300, context.Channel.EfficiencyPermille);

        var world = new FakeWorld(
            entity,
            [Planet(20, 100, 200)],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = new Dictionary<LedgerId, UInt128>(),
                [20] = new Dictionary<LedgerId, UInt128>
                {
                    [SubstanceLedgers.Protium] = new UInt128(0, 1000),
                },
            });
        var runtime = new MechanicRuntimeContext
        {
            Context = context,
            EntityId = new EntityId(10),
            StateJson = "{\"selectedSubstance\":101}",
            Turn = 0,
            World = world,
            AllProperties = MechanicContextBuilder.ResolveProperties(entity, mining, catalog),
            AllCells = context.Cells,
            Randomizer = Randomizer.Default,
            Seed = 10,
        };

        var transfer = TransferOf(await new MiningT1Mechanic().OnTickAsync(runtime));

        Assert.Equal(AccountId.From(new EntityId(20), SubstanceLedgers.Protium), transfer.From);
        Assert.Equal(AccountId.From(new EntityId(10), SubstanceLedgers.Protium), transfer.To);
        Assert.Equal(new UInt128(0, 30), transfer.Amount);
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

    private static GameProperty TankProp(string capacity = "300") =>
        new()
        {
            Id = "prop_tank",
            Title = "Бак",
            Reader = TankCapacity.Key,
            Substances = [new LedgerId(4)],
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
        properties;

    private static IReadOnlyList<GameProperty> WithCargo(params GameProperty[] properties) =>
        properties.Any(property =>
            PropertyRules.NormalizeKey(property.Reader) == CargoCapacity.Key)
            ? properties
            : [CargoProp(), .. properties];

    private static WorldEntityRecord Ship(long id, long x, long y, long? controller = null) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.PlayerShip,
            DisplayName = $"Корабль {id}",
            X = x,
            Y = y,
            ControllerPlayerId = controller,
        };

    private static WorldEntityRecord Planet(long id, long x, long y, long? controller = null) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.RockyPlanet,
            DisplayName = $"Планета {id}",
            X = x,
            Y = y,
            ControllerPlayerId = controller,
        };

    private static WorldEntityRecord Star(long id, long x, long y, long? controller = null) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.Star,
            DisplayName = $"Звезда {id}",
            X = x,
            Y = y,
            ControllerPlayerId = controller,
        };

    private static WorldEntityRecord BaseEntity(
        long id,
        long x,
        long y,
        long? controller = null) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.Base,
            DisplayName = $"База {id}",
            X = x,
            Y = y,
            ControllerPlayerId = controller,
        };

    private static FakeWorld World(
        IReadOnlyList<WorldEntityRecord> nearby,
        IReadOnlyDictionary<LedgerId, UInt128>? shipBalances = null,
        IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>? targetBalances = null,
        WorldEntityRecord? ship = null,
        IReadOnlyDictionary<long, long>? playerShips = null)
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

        return new FakeWorld(ship, nearby, balances, playerShips);
    }

    private static MechanicRuntimeContext Runtime(
        IReadOnlyList<GameProperty> properties,
        IReadOnlyList<MaterialFill> cells,
        FakeWorld world,
        PropertyChannel? channel = null,
        long turn = 0,
        string state = "{}",
        uint? selectedSubstance = null,
        bool withSelection = true)
    {
        if (withSelection)
        {
            var selection = selectedSubstance ?? DefaultSubstance(properties);
            state = WithSelected(state, selection);
        }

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

    private static uint DefaultSubstance(IReadOnlyList<GameProperty> properties)
    {
        var active = properties.FirstOrDefault(property =>
            PropertyRules.NormalizeKey(property.Reader).StartsWith("mining.", StringComparison.Ordinal));
        var key = PropertyRules.NormalizeKey(active?.Reader);
        if (string.Equals(key, MiningSettings.KeyForTier(2), StringComparison.Ordinal))
            return 206;
        if (string.Equals(key, MiningSettings.KeyForTier(3), StringComparison.Ordinal))
            return 321;
        return 101;
    }

    private static string WithSelected(string state, uint selected)
    {
        if (state.Contains("\"selectedSubstance\"", StringComparison.Ordinal))
            return state;
        var trimmed = state.Trim();
        var injection = "\"selectedSubstance\":" + selected.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (trimmed.Length <= 2)
            return "{" + injection + "}";
        return "{" + injection + "," + trimmed.TrimStart('{');
    }

    private sealed class DefaultTargetWorld : IWorldView
    {
        private readonly IReadOnlyList<WorldEntityRecord> _nearby;

        public DefaultTargetWorld(IReadOnlyList<WorldEntityRecord> nearby) =>
            _nearby = nearby;

        public Task<WorldEntityRecord?> GetEntityAsync(
            long entityId,
            CancellationToken ct = default) =>
            Task.FromResult(_nearby.FirstOrDefault(entity => entity.Id == entityId));

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x,
            long y,
            long radius,
            int limit,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>(
                _nearby.Take(limit).ToList());

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(
                new Dictionary<LedgerId, UInt128>());
    }

    private sealed class FakeWorld : IWorldView
    {
        private readonly IReadOnlyDictionary<long, long> _playerShips;

        public FakeWorld(
            WorldEntityRecord ship,
            IReadOnlyList<WorldEntityRecord> nearby,
            IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> balances,
            IReadOnlyDictionary<long, long>? playerShips = null)
        {
            Ship = ship;
            Nearby = nearby;
            Balances = balances;
            _playerShips = playerShips ?? new Dictionary<long, long>();
        }

        public WorldEntityRecord Ship { get; }
        public IReadOnlyList<WorldEntityRecord> Nearby { get; }
        public IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> Balances { get; }
        public HashSet<long> Children { get; } = [];
        public long? LastRadius { get; private set; }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default)
        {
            if (entityId == Ship.Id)
                return Task.FromResult<WorldEntityRecord?>(Ship);
            return Task.FromResult<WorldEntityRecord?>(
                Nearby.FirstOrDefault(entity => entity.Id == entityId));
        }

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x,
            long y,
            long radius,
            int limit,
            CancellationToken ct = default)
        {
            LastRadius = radius;
            var results = Nearby
                .Where(entity => InBox(entity, x, y, radius))
                .OrderBy(entity => MiningMath.DistanceSquared(x, y, entity.X, entity.Y))
                .ThenBy(entity => entity.Id)
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<WorldEntityRecord>>(results);
        }

        public Task<WorldEntityRecord?> FindNearestAllowedTargetAsync(
            long minerId,
            long x,
            long y,
            long radius,
            string targetFilter,
            long? minerControllerId,
            LedgerId? substance = null,
            CancellationToken ct = default)
        {
            LastRadius = radius;
            var best = Nearby
                .Where(entity => entity.Id != minerId)
                .Where(entity => MiningMath.IsAllowedTarget(
                    targetFilter,
                    entity.TemplateName,
                    entity.ControllerPlayerId,
                    minerControllerId))
                .Where(entity => radius <= 0 || InBox(entity, x, y, radius))
                .Where(entity => substance == null
                    || (Balances.TryGetValue(entity.Id, out var balances)
                        && balances.GetValueOrDefault(substance.Value) > UInt128.Zero))
                .OrderBy(entity => MiningMath.DistanceSquared(x, y, entity.X, entity.Y))
                .ThenBy(entity => entity.Id)
                .FirstOrDefault();
            return Task.FromResult(best);
        }

        private static bool InBox(WorldEntityRecord entity, long x, long y, long radius)
        {
            if (radius <= 0)
                return entity.X == x && entity.Y == y;

            var minX = ClampToLong((Int128)x - radius);
            var maxX = ClampToLong((Int128)x + radius);
            var minY = ClampToLong((Int128)y - radius);
            var maxY = ClampToLong((Int128)y + radius);
            return entity.X >= minX && entity.X <= maxX
                && entity.Y >= minY && entity.Y <= maxY;
        }

        private static long ClampToLong(Int128 value) =>
            value < long.MinValue ? long.MinValue
            : value > long.MaxValue ? long.MaxValue
            : (long)value;

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId,
            CancellationToken ct = default) =>
            Task.FromResult(
                Balances.TryGetValue(entityId, out var value)
                    ? value
                    : (IReadOnlyDictionary<LedgerId, UInt128>)new Dictionary<LedgerId, UInt128>());

        public Task<long?> FindPlayerShipIdAsync(
            long controllerPlayerId,
            CancellationToken ct = default) =>
            Task.FromResult(
                _playerShips.TryGetValue(controllerPlayerId, out var shipId)
                    ? shipId
                    : (long?)null);

        public Task<bool> HasChildrenAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult(Children.Contains(entityId));
    }
}
