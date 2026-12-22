using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Genesis;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public class RandomSubstanceTests
{
    [Fact]
    public void Validation_accepts_choice_and_weighted_and_rejects_bad_specs()
    {
        var choice = new RandomSubstanceSpec
        {
            Rule = "choice",
            Options =
            [
                new() { LedgerId = 104 },
                new() { LedgerId = 301, Weight = 3 },
            ],
        };
        Assert.Empty(RandomSubstanceRules.Validate(choice));

        var weighted = new RandomSubstanceSpec
        {
            Rule = "weighted",
            Options =
            [
                new() { LedgerId = 206, Weight = 2 },
                new() { LedgerId = 101, Weight = 1 },
            ],
        };
        Assert.Empty(RandomSubstanceRules.Validate(weighted));

        Assert.NotEmpty(RandomSubstanceRules.Validate(new RandomSubstanceSpec
        {
            Rule = "range",
            Options = [new() { LedgerId = 104 }],
        }));
        Assert.NotEmpty(RandomSubstanceRules.Validate(new RandomSubstanceSpec
        {
            Rule = "choice",
            Options = [],
        }));
        Assert.NotEmpty(RandomSubstanceRules.Validate(new RandomSubstanceSpec
        {
            Rule = "choice",
            Options = [new() { LedgerId = 999 }],
        }));
        Assert.NotEmpty(RandomSubstanceRules.Validate(new RandomSubstanceSpec
        {
            Rule = "choice",
            Options = [new() { LedgerId = 104 }, new() { LedgerId = 104 }],
        }));
        Assert.NotEmpty(RandomSubstanceRules.Validate(new RandomSubstanceSpec
        {
            Rule = "weighted",
            Options = [new() { LedgerId = 104, Weight = UInt128.Zero }],
        }));
        Assert.NotEmpty(RandomSubstanceRules.Validate(new RandomSubstanceSpec
        {
            Rule = "choice",
            Options = [new() { LedgerId = 104, Weight = UInt128.Zero }],
        }));
        Assert.NotEmpty(RandomSubstanceRules.Validate(null));

        var graph = new BlueprintGraph
        {
            Name = "Плохой чертёж",
            Nodes =
            [
                new()
                {
                    Id = 1,
                    Label = "Руда",
                    LedgerId = 101,
                    Mass = 10,
                    RandomSubstance = new RandomSubstanceSpec
                    {
                        Rule = "weighted",
                        Options = [new() { LedgerId = 999, Weight = 1 }],
                    },
                },
            ],
        };
        var errors = BlueprintGraphRules.Validate(graph, "Planet");
        Assert.Contains(errors, error => error.StartsWith("Ячейка #1:", StringComparison.Ordinal));
    }

    [Fact]
    public void Json_round_trip_keeps_random_substance_and_random_mass()
    {
        var graph = new BlueprintGraph
        {
            Name = "Случайная руда",
            Nodes =
            [
                new()
                {
                    Id = 1,
                    Label = "Руда",
                    LedgerId = 101,
                    Mass = UInt128.Zero,
                    RandomMass = new RandomSpec
                    {
                        Rule = "range",
                        Min = new UInt128(0, 10),
                        Max = new UInt128(0, 20),
                        Step = UInt128.One,
                    },
                    RandomSubstance = new RandomSubstanceSpec
                    {
                        Rule = "weighted",
                        Options =
                        [
                            new() { LedgerId = 104, Weight = 3 },
                            new() { LedgerId = 301, Weight = 7 },
                        ],
                    },
                },
            ],
        };

        var json = CustomBlueprintJson.Serialize(graph);
        Assert.Contains("\"randomSubstance\"", json, StringComparison.Ordinal);
        Assert.Contains("\"rule\":\"weighted\"", json, StringComparison.Ordinal);
        Assert.Contains("\"weight\":\"3\"", json, StringComparison.Ordinal);
        Assert.Contains("\"weight\":\"7\"", json, StringComparison.Ordinal);

        var restored = CustomBlueprintJson.Deserialize("Случайная руда", json);
        Assert.NotNull(restored);
        var node = Assert.Single(restored!.Nodes);
        Assert.NotNull(node.RandomMass);
        Assert.Equal("range", node.RandomMass!.Rule);
        Assert.NotNull(node.RandomSubstance);
        Assert.Equal("weighted", node.RandomSubstance!.Rule);
        Assert.Equal(2, node.RandomSubstance.Options.Count);
        Assert.Equal(104u, node.RandomSubstance.Options[0].LedgerId);
        Assert.Equal(new UInt128(0, 3), node.RandomSubstance.Options[0].Weight);
        Assert.Equal(301u, node.RandomSubstance.Options[1].LedgerId);
        Assert.Equal(new UInt128(0, 7), node.RandomSubstance.Options[1].Weight);
    }

    [Fact]
    public void Choose_is_deterministic_and_respects_rule()
    {
        var choice = new RandomSubstanceSpec
        {
            Rule = "choice",
            Options =
            [
                new() { LedgerId = 104 },
                new() { LedgerId = 206 },
                new() { LedgerId = 301 },
            ],
        };
        Assert.Equal(104u, RandomSubstanceRules.Choose(choice, 0));
        Assert.Equal(206u, RandomSubstanceRules.Choose(choice, 1));
        Assert.Equal(301u, RandomSubstanceRules.Choose(choice, 2));
        Assert.Equal(104u, RandomSubstanceRules.Choose(choice, 3));
        Assert.Equal(206u, RandomSubstanceRules.Choose(choice, 4));
        Assert.Equal(206u, RandomSubstanceRules.Choose(choice, 4));

        var weighted = new RandomSubstanceSpec
        {
            Rule = "weighted",
            Options =
            [
                new() { LedgerId = 104, Weight = 1 },
                new() { LedgerId = 301, Weight = 3 },
            ],
        };
        Assert.Equal(104u, RandomSubstanceRules.Choose(weighted, 0));
        Assert.Equal(301u, RandomSubstanceRules.Choose(weighted, 1));
        Assert.Equal(301u, RandomSubstanceRules.Choose(weighted, 2));
        Assert.Equal(301u, RandomSubstanceRules.Choose(weighted, 3));
        Assert.Equal(104u, RandomSubstanceRules.Choose(weighted, 4));
        Assert.Equal(301u, RandomSubstanceRules.Choose(weighted, 5));

        var fixedNode = new BlueprintGraphNode
        {
            Id = 1,
            Label = "Фикс",
            LedgerId = 101,
            Mass = 1,
        };
        Assert.Equal(101u, BlueprintGraphRules.ResolveLedgerId(fixedNode, 123));
    }

    [Fact]
    public void Compose_uses_random_substance_and_mass_together()
    {
        var graph = new BlueprintGraph
        {
            Name = "Случайный состав",
            Nodes =
            [
                new()
                {
                    Id = 1,
                    Label = "A",
                    LedgerId = 101,
                    Mass = UInt128.Zero,
                    RandomMass = new RandomSpec
                    {
                        Rule = "range",
                        Min = 10,
                        Max = 20,
                        Step = 1,
                    },
                    RandomSubstance = new RandomSubstanceSpec
                    {
                        Rule = "choice",
                        Options =
                        [
                            new() { LedgerId = 104 },
                            new() { LedgerId = 301, Weight = 3 },
                        ],
                    },
                },
                new()
                {
                    Id = 2,
                    Label = "B",
                    LedgerId = 102,
                    Mass = UInt128.Zero,
                    RandomMass = new RandomSpec
                    {
                        Rule = "range",
                        Min = 5,
                        Max = 15,
                        Step = 1,
                    },
                    RandomSubstance = new RandomSubstanceSpec
                    {
                        Rule = "weighted",
                        Options =
                        [
                            new() { LedgerId = 206, Weight = 1 },
                            new() { LedgerId = 321, Weight = 3 },
                        ],
                    },
                },
            ],
        };

        var allowed = new HashSet<uint> { 104, 301, 206, 321 };
        var signatures = new HashSet<string>(StringComparer.Ordinal);
        for (ulong entityId = 1; entityId <= 12; entityId++)
        {
            var composition = LabBlueprintCatalog.Compose(graph, 10000, 77, entityId, "bp_lab_rand");
            Assert.Equal(new UInt128(0, 10000),
                composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));
            Assert.All(composition.Keys, key => Assert.Contains(key.Value, allowed));
            Assert.DoesNotContain(composition.Keys, key => key.Value is 101 or 102);

            var expected = new[]
                {
                    LabBlueprintCatalog.ResolveLedgerId(graph.Nodes[0], 77, entityId, "bp_lab_rand"),
                    LabBlueprintCatalog.ResolveLedgerId(graph.Nodes[1], 77, entityId, "bp_lab_rand"),
                }
                .Distinct()
                .OrderBy(value => value)
                .ToList();
            Assert.Equal(expected, composition.Keys.Select(key => key.Value).OrderBy(value => value).ToList());

            signatures.Add(string.Join(",", expected));
        }

        Assert.True(signatures.Count > 1, "Случайный выбор должен различаться между сущностями.");
    }

    [Fact]
    public void Slot_populator_matches_composition_for_random_substance()
    {
        var graph = new BlueprintGraph
        {
            Name = "Случайная планета",
            Nodes =
            [
                new()
                {
                    Id = 1,
                    Label = "A",
                    LedgerId = 1,
                    Mass = UInt128.Zero,
                    RandomMass = new RandomSpec
                    {
                        Rule = "range",
                        Min = 10,
                        Max = 20,
                        Step = 1,
                    },
                    RandomSubstance = new RandomSubstanceSpec
                    {
                        Rule = "choice",
                        Options = [new() { LedgerId = 104 }, new() { LedgerId = 301 }],
                    },
                },
                new()
                {
                    Id = 2,
                    Label = "B",
                    LedgerId = 2,
                    Mass = UInt128.Zero,
                    RandomMass = new RandomSpec
                    {
                        Rule = "range",
                        Min = 5,
                        Max = 15,
                        Step = 1,
                    },
                    RandomSubstance = new RandomSubstanceSpec
                    {
                        Rule = "weighted",
                        Options =
                        [
                            new() { LedgerId = 206, Weight = 1 },
                            new() { LedgerId = 321, Weight = 3 },
                        ],
                    },
                },
            ],
        };
        var entry = new LabBlueprintEntry
        {
            BlueprintId = "bp_lab_rand_planet",
            Category = "Planet",
            Graph = graph,
        };
        var catalog = new LabBlueprintCatalog
        {
            Planet = entry,
            ById = new Dictionary<string, LabBlueprintEntry>(StringComparer.Ordinal)
            {
                [entry.BlueprintId] = entry,
            },
        };
        var config = new GenesisConfig
        {
            Seed = 42,
            StarterShipProtium = "0",
            EntityMasses = new Dictionary<string, string>
            {
                [EntityTemplates.RockyPlanet] = "1000000",
            },
        };
        var entity = new WorldEntityRecord
        {
            Id = 10,
            TemplateName = EntityTemplates.RockyPlanet,
            DisplayName = "P-10",
            X = 100,
            Y = 200,
            BlueprintId = entry.BlueprintId,
        };

        var compositions = GenesisComposition.Build(config, [entity], labCatalog: catalog);
        var composition = compositions[(ulong)entity.Id];
        Assert.Equal(new UInt128(0, 1000000),
            composition.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount));

        var expectedFirst = LabBlueprintCatalog.ResolveLedgerId(graph.Nodes[0], 42, 10, entry.BlueprintId);
        var expectedSecond = LabBlueprintCatalog.ResolveLedgerId(graph.Nodes[1], 42, 10, entry.BlueprintId);
        Assert.Contains(new LedgerId(expectedFirst), composition.Keys);
        Assert.Contains(new LedgerId(expectedSecond), composition.Keys);

        var plan = GenesisSynthesisPlanner.Build(
            compositions.Select(pair => (new EntityId(pair.Key), pair.Value)).ToList(), []);
        var minted = plan.MintToEntity
            .Where(item => item.EntityId.Value == (ulong)entity.Id)
            .GroupBy(item => item.Substance)
            .ToDictionary(
                group => group.Key,
                group => group.Aggregate(UInt128.Zero, (sum, item) => sum + item.Amount));

        var populated = GenesisSlotPopulator.Populate(
            [entity], plan, catalog, null, (ulong)config.Seed);
        var record = Assert.Single(populated);
        Assert.Equal(entry.BlueprintId, record.BlueprintId);

        var slots = BlueprintSerializer.Deserialize(record.SlotsJson);
        Assert.NotNull(slots);
        var flat = BlueprintValidator.FlattenTotalMaterials(slots!);
        Assert.Equal(minted, flat);
        Assert.Equal(new LedgerId(expectedFirst), slots!.Materials["n1"].LedgerId);
        Assert.Equal(new LedgerId(expectedSecond), slots.Materials["n2"].LedgerId);
        Assert.Equal(minted.Values.Aggregate(UInt128.Zero, (sum, amount) => sum + amount),
            slots.Materials.Values.Aggregate(UInt128.Zero, (sum, fill) => sum + fill.Mass));
    }

    [Fact]
    public void Sample_seed_selects_an_option_of_the_cell()
    {
        var node = new BlueprintGraphNode
        {
            Id = 1,
            Label = "Руда",
            LedgerId = 101,
            Mass = UInt128.Zero,
            RandomSubstance = new RandomSubstanceSpec
            {
                Rule = "weighted",
                Options =
                [
                    new() { LedgerId = 104, Weight = 1 },
                    new() { LedgerId = 301, Weight = 3 },
                ],
            },
        };
        var options = new HashSet<uint> { 104, 301 };
        for (var index = 0; index < 10; index++)
        {
            var seed = RandomSeed.FromText("bp_lab_sample", 0, (ulong)index, (ulong)node.Id, 1UL);
            var ledgerId = BlueprintGraphRules.ResolveLedgerId(node, seed);
            Assert.Contains(ledgerId, options);
            var tier = SubstanceLedgers.GetTier(new LedgerId(ledgerId));
            Assert.Equal(ledgerId == 104 ? 1 : 3, tier);
            Assert.False(string.IsNullOrWhiteSpace(SubstanceNames.GetName(new LedgerId(ledgerId))));
        }
    }
}
