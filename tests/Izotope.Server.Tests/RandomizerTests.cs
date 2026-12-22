using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Tests;

public class RandomizerTests
{
    [Fact]
    public void Range_is_deterministic_bounded_and_steps()
    {
        var spec = new RandomSpec
        {
            Rule = "range",
            Min = new UInt128(0, 100),
            Max = new UInt128(0, 200),
            Step = new UInt128(0, 10),
        };

        var first = Randomizer.Roll(spec, RandomSeed.From(1, 2, 3));
        var again = Randomizer.Roll(spec, RandomSeed.From(1, 2, 3));
        var other = Randomizer.Roll(spec, RandomSeed.From(4, 5, 6));

        Assert.Equal(first, again);
        Assert.InRange(first, new UInt128(0, 100), new UInt128(0, 200));
        Assert.Equal(UInt128.Zero, first % new UInt128(0, 10));
        Assert.NotEqual(first, other);
    }

    [Fact]
    public void Weighted_and_choice_use_values()
    {
        var weighted = new RandomSpec
        {
            Rule = "weighted",
            Values =
            [
                new RandomValue { Value = new UInt128(0, 10), Weight = new UInt128(0, 1) },
                new RandomValue { Value = new UInt128(0, 20), Weight = new UInt128(0, 9) },
            ],
        };
        var choice = new RandomSpec
        {
            Rule = "choice",
            Values =
            [
                new RandomValue { Value = new UInt128(0, 7) },
                new RandomValue { Value = new UInt128(0, 8) },
            ],
        };

        Assert.Equal(new UInt128(0, 20), Randomizer.Roll(weighted, new UInt128(0, 5)));
        Assert.Contains(Randomizer.Roll(choice, new UInt128(0, 5)),
            new[] { new UInt128(0, 7), new UInt128(0, 8) });
    }

    [Fact]
    public void Validation_rejects_bad_range_and_weights()
    {
        var badRange = new RandomSpec
        {
            Rule = "range",
            Min = new UInt128(0, 10),
            Max = new UInt128(0, 5),
        };
        Assert.NotEmpty(RandomRules.Validate(badRange));

        var badWeight = new RandomSpec
        {
            Rule = "weighted",
            Values = [new RandomValue { Value = new UInt128(0, 1), Weight = UInt128.Zero }],
        };
        Assert.NotEmpty(RandomRules.Validate(badWeight));
    }

    [Fact]
    public void Blueprint_accepts_random_mass_and_round_trips()
    {
        var spec = new RandomSpec
        {
            Rule = "range",
            Min = new UInt128(0, 10),
            Max = new UInt128(0, 20),
            Step = new UInt128(0, 2),
        };
        var graph = new BlueprintGraph
        {
            Name = "Случайный",
            Nodes = [new() { Id = 1, Label = "Руда", LedgerId = 316, Mass = UInt128.Zero, RandomMass = spec }],
        };

        Assert.Empty(BlueprintGraphRules.Validate(graph, "Planet"));
        var json = Izotope.Infrastructure.Blueprints.CustomBlueprintJson.Serialize(graph);
        var restored = Izotope.Infrastructure.Blueprints.CustomBlueprintJson.Deserialize("Случайный", json);
        Assert.NotNull(restored);
        Assert.Equal("range", restored!.Nodes[0].RandomMass!.Rule);
        Assert.Equal(new UInt128(0, 10), restored.Nodes[0].RandomMass!.Min);
    }

    [Fact]
    public void Genesis_random_mass_is_stable_for_entity_and_varies_between_entities()
    {
        var graph = new BlueprintGraph
        {
            Name = "Случайная планета",
            Nodes =
            [
                new() { Id = 1, Label = "A", LedgerId = 1, Mass = UInt128.Zero,
                    RandomMass = new RandomSpec { Rule = "range", Min = 1, Max = 100, Step = 1 } },
                new() { Id = 2, Label = "B", LedgerId = 5, Mass = UInt128.Zero,
                    RandomMass = new RandomSpec { Rule = "range", Min = 1, Max = 100, Step = 1 } },
            ],
        };

        var first = Izotope.Genesis.LabBlueprintCatalog.Compose(graph, 1000, 42, 1, "bp_random");
        var same = Izotope.Genesis.LabBlueprintCatalog.Compose(graph, 1000, 42, 1, "bp_random");
        var other = Izotope.Genesis.LabBlueprintCatalog.Compose(graph, 1000, 42, 2, "bp_random");

        Assert.Equal(first, same);
        Assert.NotEqual(first, other);
    }
}
