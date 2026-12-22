using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Genesis;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public class GenesisBlueprintTests
{
    [Fact]
    public void Distribute_exact_parts_keeps_the_exact_sum()
    {
        var parts = IntegerShareDistributor.DistributeExactParts(
            new UInt128(0, 100),
            [new UInt128(0, 1), new UInt128(0, 2), new UInt128(0, 3)]);

        Assert.Equal(3, parts.Count);
        Assert.Equal(new UInt128(0, 100), parts.Aggregate(UInt128.Zero, (sum, part) => sum + part));
    }

    [Fact]
    public void Planner_places_arbitrary_t0_t1_t3_shares_into_mint_to_entity()
    {
        var body = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(2)] = new UInt128(0, 100),
            [SubstanceLedgers.Protium] = new UInt128(0, 500),
            [SubstanceLedgers.StormAmmonia] = new UInt128(0, 500),
        };
        var plan = GenesisSynthesisPlanner.Build([(new EntityId(10), body)], []);

        Assert.Contains(plan.MintToEntity, x =>
            x.EntityId.Value == 10 && x.Substance == new LedgerId(2) && x.Amount == new UInt128(0, 100));
        Assert.Contains(plan.MintToEntity, x =>
            x.EntityId.Value == 10 && x.Substance == SubstanceLedgers.Protium && x.Amount == new UInt128(0, 500));
        Assert.Contains(plan.MintToEntity, x =>
            x.EntityId.Value == 10 && x.Substance == SubstanceLedgers.StormAmmonia && x.Amount == new UInt128(0, 500));

        var directTotal = plan.MintToEntity
            .Where(x => SubstanceLedgers.GetTier(x.Substance) == 0)
            .Aggregate(UInt128.Zero, (sum, x) => sum + x.Amount);
        var emission = plan.Emission.Values.Aggregate(UInt128.Zero, (sum, x) => sum + x);
        var vault = plan.ToVault
            .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 0)
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
        var entropy = plan.Entropy.Values.Aggregate(UInt128.Zero, (sum, x) => sum + x);

        Assert.Equal(new UInt128(0, 100), directTotal);
        Assert.Equal(emission, vault + entropy + directTotal);
    }

    [Fact]
    public void Slot_populator_builds_lab_slots_from_plan_masses()
    {
        var graph = new BlueprintGraph
        {
            Name = "Планета",
            Nodes =
            [
                new() { Id = 1, Label = "Ядро", LedgerId = 2, Mass = 1 },
                new() { Id = 2, Label = "Протий", LedgerId = 101, Mass = 5 },
                new() { Id = 3, Label = "Аммиак", LedgerId = 312, Mass = 2 },
            ],
        };
        var catalog = new LabBlueprintCatalog
        {
            Planet = new LabBlueprintEntry { BlueprintId = "bp_lab_planet_test", Category = "Planet", Graph = graph },
        };
        var entity = Entity(10, EntityTemplates.RockyPlanet, "bp_lab_planet_test");
        var final = new Dictionary<ulong, IReadOnlyDictionary<LedgerId, UInt128>>
        {
            [10] = new Dictionary<LedgerId, UInt128>
            {
                [new LedgerId(2)] = new UInt128(0, 100),
                [SubstanceLedgers.Protium] = new UInt128(0, 500),
                [SubstanceLedgers.StormAmmonia] = new UInt128(0, 500),
            },
        };
        var plan = GenesisSynthesisPlanner.Build([(new EntityId(10), final[10])], []);

        var populated = GenesisSlotPopulator.Populate([entity], plan, catalog);
        Assert.Equal("bp_lab_planet_test", populated[0].BlueprintId);
        Assert.Equal(entity.Properties, populated[0].Properties);
        var node = BlueprintSerializer.Deserialize(populated[0].SlotsJson);

        Assert.NotNull(node);
        Assert.Equal("bp_lab_planet_test", node!.BlueprintId);
        var flat = BlueprintValidator.FlattenTotalMaterials(node);
        Assert.Equal(new UInt128(0, 100), flat[new LedgerId(2)]);
        Assert.Equal(new UInt128(0, 500), flat[SubstanceLedgers.Protium]);
        Assert.Equal(new UInt128(0, 500), flat[SubstanceLedgers.StormAmmonia]);
        Assert.Equal(new UInt128(0, 100), node.Materials["n1"].Mass);
        Assert.Equal(new UInt128(0, 500), node.Materials["n2"].Mass);
        Assert.Equal(new UInt128(0, 500), node.Materials["n3"].Mass);
    }

    [Fact]
    public void Lab_catalog_scales_cells_to_template_mass_and_populates_slots()
    {
        var path = Path.Combine(Path.GetTempPath(), "izotope-lab-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path,
                """
                [
                  {"blueprintId":"bp_lab_star_test","displayName":"Звезда","category":"Star","resultTemplate":"Star","graphJson":"{\"nodes\":[{\"id\":1,\"label\":\"Ядро\",\"ledgerId\":2,\"mass\":\"1\"}]}"},
                  {"blueprintId":"bp_lab_planet_test","displayName":"Планета","category":"Planet","resultTemplate":"RockyPlanet","graphJson":"{\"nodes\":[{\"id\":1,\"label\":\"Ядро\",\"ledgerId\":2,\"mass\":\"1\"},{\"id\":2,\"label\":\"Протий\",\"ledgerId\":101,\"mass\":\"5\"},{\"id\":3,\"label\":\"Аммиак\",\"ledgerId\":312,\"mass\":\"2\"}]}"}
                ]
                """);

            var catalog = LabBlueprintCatalog.Load(path);
            Assert.NotNull(catalog.Star);
            Assert.NotNull(catalog.Planet);

            var config = new GenesisConfig
            {
                StarterShipProtium = "0",
                EntityMasses = new Dictionary<string, string>
                {
                    [EntityTemplates.Star] = "2000000000000000000",
                    [EntityTemplates.RockyPlanet] = "170000000000000000",
                },
            };
            var entities = new List<WorldEntityRecord>
            {
                Entity(1, EntityTemplates.Star, "bp_lab_star_test"),
                Entity(2, EntityTemplates.RockyPlanet, "bp_lab_planet_test"),
            };

            var compositions = GenesisComposition.Build(config, entities, labCatalog: catalog);
            Assert.Equal(config.GetEntityMass(EntityTemplates.Star),
                compositions[1].Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
            Assert.Equal(config.GetEntityMass(EntityTemplates.RockyPlanet),
                compositions[2].Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));

            var bodies = compositions
                .Select(pair => (new EntityId(pair.Key), pair.Value))
                .ToList();
            var plan = GenesisSynthesisPlanner.Build(bodies, []);
            var populated = GenesisSlotPopulator.Populate(entities, plan, catalog);

            Assert.Equal(2, populated.Count);
            foreach (var record in populated)
            {
                var node = BlueprintSerializer.Deserialize(record.SlotsJson);
                Assert.NotNull(node);
                Assert.StartsWith("bp_lab_", node!.BlueprintId);
            }
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Spawn_creates_count_with_blueprint_and_properties()
    {
        var catalog = SpawnCatalog();
        var config = SpawnConfig();

        var result = GenesisSpawner.Spawn(config, catalog);

        Assert.Equal(2, result.Bodies.Count(body => body.TemplateName == EntityTemplates.Star));
        Assert.Equal(3, result.Bodies.Count(body => body.TemplateName == EntityTemplates.Planet));

        var star = result.Bodies.First(body => body.TemplateName == EntityTemplates.Star);
        Assert.Equal("bp_lab_star_test", star.BlueprintId);
        Assert.Equal(["prop_growth"], star.Properties);

        var planets = result.Bodies.Where(body => body.TemplateName == EntityTemplates.Planet).ToList();
        Assert.All(planets, planet =>
        {
            Assert.Equal("bp_lab_planet_test", planet.BlueprintId);
            Assert.Contains(planet.ParentEntityId, result.Bodies
                .Where(body => body.TemplateName == EntityTemplates.Star)
                .Select(body => (long?)body.Id));
        });

        var entities = result.Bodies.Append(result.Ship).ToList();
        var compositions = GenesisComposition.Build(
            config, entities, labCatalog: catalog, targetMasses: result.TargetMasses);
        Assert.Equal(new UInt128(0, 800),
            compositions[(ulong)star.Id].Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
        Assert.All(planets, planet => Assert.Equal(new UInt128(0, 2000),
            compositions[(ulong)planet.Id].Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount)));

        var bodies = compositions
            .Select(pair => (new EntityId(pair.Key), pair.Value))
            .ToList();
        var plan = GenesisSynthesisPlanner.Build(bodies, []);
        var populated = GenesisSlotPopulator.Populate(entities, plan, catalog);

        var planetRecord = populated.First(entity => entity.TemplateName == EntityTemplates.Planet);
        var starRecord = populated.First(entity => entity.TemplateName == EntityTemplates.Star);
        Assert.Equal("bp_lab_planet_test", planetRecord.BlueprintId);
        Assert.Equal(["prop_growth"], planetRecord.Properties);
        Assert.Equal("bp_lab_star_test", starRecord.BlueprintId);
        Assert.Equal(["prop_growth"], starRecord.Properties);

        var planetNode = BlueprintSerializer.Deserialize(planetRecord.SlotsJson);
        Assert.NotNull(planetNode);
        var planetFlat = BlueprintValidator.FlattenTotalMaterials(planetNode!);
        var minted = plan.MintToEntity
            .Where(item => item.EntityId.Value == (ulong)planetRecord.Id)
            .GroupBy(item => item.Substance)
            .ToDictionary(group => group.Key, group => group.Aggregate(UInt128.Zero, (sum, item) => sum + item.Amount));
        Assert.Equal(minted, planetFlat);
    }

    [Fact]
    public void Player_ship_uses_starter_when_blueprint_is_empty()
    {
        var config = ShipConfig(blueprintId: "", mass: "");
        var result = GenesisSpawner.Spawn(config, new LabBlueprintCatalog());

        Assert.Equal(BlueprintRegistry.ShipStarterId, result.Ship.BlueprintId);
        Assert.Empty(result.Ship.Properties);
        Assert.Equal(EntityTemplates.Ship, result.Ship.TemplateName);
        Assert.Equal(new UInt128(0, 5_000_000), result.TargetMasses[(ulong)result.Ship.Id]);
    }

    [Fact]
    public void Player_ship_uses_lab_blueprint_scaled_to_mass()
    {
        var config = ShipConfig("bp_lab_ship_test", "5000000");
        var catalog = ShipCatalog();

        var result = GenesisSpawner.Spawn(config, catalog);

        Assert.Equal("bp_lab_ship_test", result.Ship.BlueprintId);
        Assert.Equal(["prop_ship_test"], result.Ship.Properties);
        Assert.Equal(EntityTemplates.Ship, result.Ship.TemplateName);
        Assert.Equal(new UInt128(0, 5_000_000), result.TargetMasses[(ulong)result.Ship.Id]);

        var entities = result.Bodies.Append(result.Ship).ToList();
        var compositions = GenesisComposition.Build(
            config, entities, labCatalog: catalog, targetMasses: result.TargetMasses);
        var composition = compositions[(ulong)result.Ship.Id];

        Assert.Equal(new UInt128(0, 5_000_000),
            composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
        Assert.DoesNotContain(SubstanceLedgers.Protium, composition.Keys);
        Assert.Contains(new LedgerId(214), composition.Keys);
        Assert.Contains(new LedgerId(210), composition.Keys);
        Assert.Contains(new LedgerId(316), composition.Keys);

        var plan = GenesisSynthesisPlanner.Build(
            compositions.Select(pair => (new EntityId(pair.Key), pair.Value)).ToList(), []);
        var minted = plan.MintToEntity
            .Where(item => item.EntityId.Value == (ulong)result.Ship.Id)
            .ToList();
        Assert.Equal(new UInt128(0, 5_000_000),
            minted.Aggregate(UInt128.Zero, (sum, item) => sum + item.Amount));

        var populated = GenesisSlotPopulator.Populate(entities, plan, catalog)
            .First(entity => entity.Id == result.Ship.Id);
        Assert.Equal("bp_lab_ship_test", populated.BlueprintId);
        Assert.Equal(["prop_ship_test"], populated.Properties);

        var node = BlueprintSerializer.Deserialize(populated.SlotsJson);
        Assert.NotNull(node);
        var flat = BlueprintValidator.FlattenTotalMaterials(node!);
        Assert.Equal(new UInt128(0, 5_000_000),
            flat.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
        Assert.Equal(composition, flat);
    }

    [Fact]
    public void Lab_ship_composition_ignores_starter_protium_extra()
    {
        var config = ShipConfig("bp_lab_ship_test", "5000000", starterProtium: "10000");
        var catalog = ShipCatalog();
        var result = GenesisSpawner.Spawn(ShipConfig("bp_lab_ship_test", "5000000"), catalog);
        var entities = result.Bodies.Append(result.Ship).ToList();

        var compositions = GenesisComposition.Build(
            config, entities, labCatalog: catalog, targetMasses: result.TargetMasses);
        var composition = compositions[(ulong)result.Ship.Id];

        Assert.Equal(new UInt128(0, 5_000_000),
            composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
    }

    [Fact]
    public void Lab_ship_with_fuel_over_tank_capacity_fails_build()
    {
        var graph = new BlueprintGraph
        {
            Name = "Корабль с баком",
            Nodes = [new() { Id = 1, Label = "Топливо", LedgerId = 101, Mass = 100 }],
            Properties =
            [
                new() { PropertyId = "prop_fuel" },
                new() { PropertyId = "prop_tank" },
            ],
        };
        var entry = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_fuel_ship",
            Category = "Ship",
            Graph = graph,
        };
        var catalog = new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [entry.BlueprintId] = entry,
            },
        };
        var config = ShipConfig("bp_lab_fuel_ship", "5000000", starterProtium: "10000");
        var result = GenesisSpawner.Spawn(config, catalog);
        var record = result.Ship;
        Assert.Equal(["prop_fuel", "prop_tank"], record.Properties);

        var propertyCatalog = new Dictionary<string, GameProperty>(StringComparer.Ordinal)
        {
            ["prop_fuel"] = new()
            {
                Id = "prop_fuel",
                Title = "Топливо",
                Reader = "fuel",
                Substances = [SubstanceLedgers.Protium],
                Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["burn_substance"] = "101",
                },
            },
            ["prop_tank"] = new()
            {
                Id = "prop_tank",
                Title = "Бак",
                Reader = "tank",
                Substances = [SubstanceLedgers.Protium],
                Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["capacity"] = "50000",
                },
            },
        };

        var error = Assert.Throws<InvalidOperationException>(() =>
            GenesisComposition.Build(
                config,
                [record],
                labCatalog: catalog,
                targetMasses: result.TargetMasses,
                propertyCatalog: propertyCatalog));
        Assert.Contains("Топливо в чертеже:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Legacy_ship_composition_still_adds_starter_protium()
    {
        var config = new GenesisConfig
        {
            StarterShipProtium = "10000",
            EntityMasses = new Dictionary<string, string>
            {
                [EntityTemplates.PlayerShip] = "1000",
            },
        };
        var record = Entity(5, EntityTemplates.PlayerShip);

        var compositions = GenesisComposition.Build(config, [record]);
        var composition = compositions[5];

        Assert.Equal(new UInt128(0, 11_000),
            composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
    }

    [Fact]
    public void Player_ship_mass_defaults_to_blueprint_cells()
    {
        var config = ShipConfig("bp_lab_ship_test", "");
        var catalog = ShipCatalog();

        var result = GenesisSpawner.Spawn(config, catalog);

        Assert.Equal(new UInt128(0, 149), result.TargetMasses[(ulong)result.Ship.Id]);
    }

    [Fact]
    public void Player_ship_selects_blueprint_by_role()
    {
        var config = ShipConfig("", "5000000", role: "player_start");
        var catalog = ShipCatalog("player_start");

        var result = GenesisSpawner.Spawn(config, catalog);

        Assert.Equal("bp_lab_ship_test", result.Ship.BlueprintId);
        Assert.Equal(["prop_ship_test"], result.Ship.Properties);
        Assert.Equal(new UInt128(0, 5_000_000), result.TargetMasses[(ulong)result.Ship.Id]);
    }

    [Fact]
    public void Player_ship_role_without_match_fails()
    {
        var config = ShipConfig("", "5000000", role: "player_start");

        var error = Assert.Throws<InvalidOperationException>(() =>
            GenesisSpawner.Spawn(config, ShipCatalog()));
        Assert.Contains("нет Ship-чертежа", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Player_ship_role_with_two_matches_fails()
    {
        var config = ShipConfig("", "5000000", role: "player_start");
        var first = ShipEntry("bp_lab_ship_a", "player_start");
        var second = ShipEntry("bp_lab_ship_b", "player_start");
        var catalog = new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [first.BlueprintId] = first,
                [second.BlueprintId] = second,
            },
        };

        var error = Assert.Throws<InvalidOperationException>(() =>
            GenesisSpawner.Spawn(config, catalog));
        Assert.Contains("ровно один", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Player_ship_explicit_blueprint_overrides_role()
    {
        var config = ShipConfig("bp_lab_ship_b", "5000000", role: "player_start");
        var first = ShipEntry("bp_lab_ship_a", "player_start");
        var second = ShipEntry("bp_lab_ship_b");
        var catalog = new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [first.BlueprintId] = first,
                [second.BlueprintId] = second,
            },
        };

        var result = GenesisSpawner.Spawn(config, catalog);

        Assert.Equal("bp_lab_ship_b", result.Ship.BlueprintId);
    }

    [Fact]
    public void Player_ship_rejects_non_ship_blueprint()
    {
        var entry = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_planet_test",
            Category = "Planet",
            Graph = ShipGraph(),
        };
        var catalog = new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [entry.BlueprintId] = entry,
            },
        };

        var error = Assert.Throws<InvalidOperationException>(() =>
            GenesisSpawner.Spawn(ShipConfig(entry.BlueprintId, "5000000"), catalog));
        Assert.Contains("нужен Ship", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Player_ship_rejects_invalid_blueprint()
    {
        var graph = new BlueprintGraph
        {
            Name = "Плохой корабль",
            Nodes = [new() { Id = 1, Label = "Пусто", LedgerId = 214, Mass = 0 }],
        };
        var entry = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_bad_ship",
            Category = "Ship",
            Graph = graph,
        };
        var catalog = new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [entry.BlueprintId] = entry,
            },
        };

        var error = Assert.Throws<InvalidOperationException>(() =>
            GenesisSpawner.Spawn(ShipConfig(entry.BlueprintId, "5000000"), catalog));
        Assert.Contains("невалиден", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Player_and_agent_cargo_stays_out_of_ship_slots()
    {
        var catalog = ShipCatalog();
        var config = ShipConfig(
            "bp_lab_ship_test",
            "5000000",
            cargo: new Dictionary<string, string>
            {
                ["101"] = "10",
            });
        var spawned = GenesisSpawner.Spawn(config, catalog);
        var ship = WithController(spawned.Ship, 1001);
        var agent = WithController(spawned.Ship, 1002, id: spawned.Ship.Id + 1000);
        var entities = new List<WorldEntityRecord> { ship, agent };
        var masses = new Dictionary<ulong, UInt128>(spawned.TargetMasses)
        {
            [(ulong)agent.Id] = spawned.TargetMasses[(ulong)spawned.Ship.Id],
        };

        var compositions = GenesisComposition.Build(
            config, entities, labCatalog: catalog, targetMasses: masses);

        foreach (var entity in entities)
        {
            var composition = compositions[(ulong)entity.Id];
            Assert.Equal(new UInt128(0, 5_000_010),
                composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
            Assert.Equal(new UInt128(0, 10), composition[SubstanceLedgers.Protium]);
        }

        var plan = GenesisSynthesisPlanner.Build(
            compositions.Select(pair => (new EntityId(pair.Key), pair.Value)).ToList(), []);
        var populated = GenesisSlotPopulator.Populate(
            entities, plan, catalog, config.GetPlayerShipCargo());

        foreach (var entity in populated)
        {
            var slots = BlueprintSerializer.Deserialize(entity.SlotsJson);
            Assert.NotNull(slots);
            var flat = BlueprintValidator.FlattenTotalMaterials(slots!);
            Assert.Equal(new UInt128(0, 5_000_000),
                flat.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
            Assert.DoesNotContain(SubstanceLedgers.Protium, flat.Keys);
        }
    }

    [Fact]
    public void Player_cargo_above_tank_capacity_is_not_blueprint_fuel()
    {
        var graph = new BlueprintGraph
        {
            Name = "Корабль с баком",
            Nodes = [new() { Id = 1, Label = "Корпус", LedgerId = 201, Mass = 1 }],
            Properties =
            [
                new() { PropertyId = "prop_fuel" },
                new() { PropertyId = "prop_tank" },
            ],
        };
        var entry = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_fuel_ship",
            Category = "Ship",
            Graph = graph,
        };
        var catalog = new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [entry.BlueprintId] = entry,
            },
        };
        var config = ShipConfig(
            "bp_lab_fuel_ship",
            "5000000",
            cargo: new Dictionary<string, string>
            {
                ["101"] = "52000",
            });
        var spawned = GenesisSpawner.Spawn(config, catalog);
        var ship = WithController(spawned.Ship, 1001);
        var propertyCatalog = new Dictionary<string, GameProperty>(StringComparer.Ordinal)
        {
            ["prop_fuel"] = new()
            {
                Id = "prop_fuel",
                Title = "Топливо",
                Reader = "fuel",
                Substances = [SubstanceLedgers.Protium],
                Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["burn_substance"] = "101",
                },
            },
            ["prop_tank"] = new()
            {
                Id = "prop_tank",
                Title = "Бак",
                Reader = "tank",
                Substances = [SubstanceLedgers.Protium],
                Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["capacity"] = "50000",
                },
            },
        };

        var compositions = GenesisComposition.Build(
            config,
            [ship],
            labCatalog: catalog,
            targetMasses: spawned.TargetMasses,
            propertyCatalog: propertyCatalog);

        var composition = compositions[(ulong)ship.Id];
        Assert.Equal(new UInt128(0, 52_000), composition[SubstanceLedgers.Protium]);
        Assert.Equal(new UInt128(0, 5_052_000),
            composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
    }

    private static WorldEntityRecord WithController(WorldEntityRecord source, long playerId, long? id = null) => new()
    {
        Id = id ?? source.Id,
        TemplateName = source.TemplateName,
        DisplayName = source.DisplayName,
        X = source.X,
        Y = source.Y,
        SlotsJson = source.SlotsJson,
        ParentEntityId = source.ParentEntityId,
        BlueprintId = source.BlueprintId,
        Properties = source.Properties,
        State = source.State,
        ControllerPlayerId = playerId,
    };

    private static GenesisConfig ShipConfig(
        string blueprintId,
        string mass,
        string role = "",
        string starterProtium = "0",
        Dictionary<string, string>? cargo = null) => new()
    {
        Seed = 42,
        StarterShipProtium = starterProtium,
        PlayerShip = new GenesisConfig.PlayerShipConfig
        {
            BlueprintId = blueprintId,
            Role = role,
            Mass = mass,
            Cargo = cargo ?? new Dictionary<string, string>(),
        },
        SpiralGalaxy = new GenesisConfig.SpiralGalaxyConfig
        {
            Radius = 500_000,
            CoreRadius = 100_000,
            CoreStars = 20,
            ArmStars = 20,
            BridgeStars = 5,
        },
        PlanetGeneration = new GenesisConfig.PlanetGenerationConfig
        {
            MinOrbitRadius = 1_000,
            MaxOrbitRadius = 2_000,
            MinDistanceBetweenPlanets = 100,
        },
    };

    private static LabBlueprintCatalog ShipCatalog(params string[] roles)
    {
        var entry = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_ship_test",
            Category = "Ship",
            Graph = ShipGraph(roles),
        };
        return new LabBlueprintCatalog
        {
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [entry.BlueprintId] = entry,
            },
        };
    }

    private static LabBlueprintEntry ShipEntry(string blueprintId, params string[] roles) => new()
    {
        BlueprintId = blueprintId,
        Category = "Ship",
        Graph = ShipGraph(roles),
    };

    private static BlueprintGraph ShipGraph(params string[] roles) => new()
    {
        Name = "Корабль игрока",
        Nodes =
        [
            new() { Id = 1, Label = "Корпус", LedgerId = 214, Mass = 123 },
            new() { Id = 2, Label = "Кабина", LedgerId = 210, Mass = 12 },
            new() { Id = 3, Label = "Двигатель", LedgerId = 316, Mass = 14 },
        ],
        Properties = [new() { PropertyId = "prop_ship_test" }],
        Roles = roles,
    };

    private static GenesisConfig Config() => new()
    {
        StarterShipProtium = "0",
        EntityMasses = new Dictionary<string, string>
        {
            [EntityTemplates.RockyPlanet] = "800",
        },
    };

    private static LabBlueprintCatalog SpawnCatalog()
    {
        var starGraph = new BlueprintGraph
        {
            Name = "Звезда",
            Nodes = [new() { Id = 1, Label = "Ядро", LedgerId = 2, Mass = 1 }],
            Properties = [new() { PropertyId = "prop_growth" }],
        };
        var planetGraph = new BlueprintGraph
        {
            Name = "Планета",
            Nodes =
            [
                new() { Id = 1, Label = "Ядро", LedgerId = 2, Mass = 1 },
                new() { Id = 2, Label = "Протий", LedgerId = 101, Mass = 5 },
                new() { Id = 3, Label = "Аммиак", LedgerId = 312, Mass = 2 },
            ],
            Properties = [new() { PropertyId = "prop_growth" }],
        };
        var star = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_star_test",
            Category = "Star",
            Graph = starGraph,
        };
        var planet = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_planet_test",
            Category = "Planet",
            Graph = planetGraph,
        };
        return new LabBlueprintCatalog
        {
            Star = star,
            Planet = planet,
            ById = new Dictionary<string, LabBlueprintEntry>
            {
                [star.BlueprintId] = star,
                [planet.BlueprintId] = planet,
            },
        };
    }

    private static GenesisConfig SpawnConfig() => new()
    {
        Seed = 42,
        StarterShipProtium = "0",
        SpiralGalaxy = new GenesisConfig.SpiralGalaxyConfig
        {
            Radius = 500_000,
            CoreRadius = 100_000,
            CoreStars = 20,
            ArmStars = 20,
            BridgeStars = 5,
        },
        PlanetGeneration = new GenesisConfig.PlanetGenerationConfig
        {
            MinOrbitRadius = 1_000,
            MaxOrbitRadius = 2_000,
            MinDistanceBetweenPlanets = 100,
        },
        Spawn =
        [
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "bp_lab_star_test",
                Count = 2,
                Mass = "800",
                Placement = "star",
            },
            new GenesisConfig.SpawnConfig
            {
                BlueprintId = "bp_lab_planet_test",
                Count = 3,
                Mass = "2000",
                Placement = "planet",
            },
        ],
    };

    private static WorldEntityRecord Entity(long id, string template, string? blueprintId = null) => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = "P-" + id,
        X = 100,
        Y = 200,
        BlueprintId = blueprintId,
    };
}
