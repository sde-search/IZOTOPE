using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class PropertyConstructorTests
{
    [Fact]
    public void Draft_cannot_be_attached_and_weights_must_sum_to_1000()
    {
        var draft = new GameProperty
        {
            Id = "prop_n_1",
            Title = "Прочность",
            Axes = [new PropertyAxisRule("shielding", false)],
        };
        var speed = PropertyCatalog.BuiltIn.Single(p => p.Id == "speed");
        var graph = new BlueprintGraph
        {
            Name = "Корпус",
            Nodes =
            [
                new() { Id = 1, Label = "Рама", LedgerId = 201, Role = "hull" },
            ],
            Links = [],
            Properties =
            [
                new() { PropertyId = draft.Id, Weights = [new("shielding", 1000)] },
                new() { PropertyId = speed.Id, Weights = [new("energyOutput", 400), new("density", 400)] },
            ],
        };
        var catalog = PropertyCatalog.BuiltIn.Append(draft).ToDictionary(p => p.Id);
        var errors = PropertyRules.ValidateUses(graph, graph.Properties, catalog);

        Assert.DoesNotContain(errors, e => e.Contains("Черновик", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("1000", StringComparison.Ordinal));
    }

    [Fact]
    public void Speed_is_absent_when_the_weighted_axes_score_zero()
    {
        var speed = PropertyCatalog.BuiltIn.Single(p => p.Id == "speed");
        var graph = new BlueprintGraph
        {
            Name = "Якорь",
            Nodes = [new() { Id = 1, Label = "Корпус", LedgerId = SubstanceLedgers.Anchor.Value, Role = "hull" }],
            Links = [],
        };
        var weights = new PropertyWeight[] { new("energyOutput", 0), new("density", 1000) };
        var score = PropertyValue.Score(graph, speed, weights, MaterialTraitRegistry.Baseline);

        Assert.Equal(0, score);
    }

    [Fact]
    public void Edited_speed_keeps_its_reader_and_replaces_the_axes()
    {
        var speed = PropertyCatalog.BuiltIn.Single(p => p.Id == "speed");
        var edited = speed.WithDependencies(
            "Скорость",
            [new PropertyAxisRule("decayPower", false)],
            [new PropertyWeight("decayPower", 1000)]);

        Assert.Equal("speed", edited.Reader);
        Assert.Equal("hull", edited.ReadRoles[0]);
        Assert.Equal("decayPower", edited.Axes[0].Axis);
        Assert.Equal(1000, edited.StarterWeights[0].Weight);
    }

    [Fact]
    public void Speed_reads_only_hull_and_engine_roles()
    {
        var speed = PropertyCatalog.BuiltIn.Single(p => p.Id == "speed");
        var graph = new BlueprintGraph
        {
            Name = "Экипаж",
            Nodes = [new() { Id = 1, Label = "Экипаж", LedgerId = SubstanceLedgers.Impulse.Value, Role = "lifesupport" }],
            Links = [],
            Properties = [new() { PropertyId = "speed", Weights = [new("energyOutput", 1000), new("density", 0)] }],
        };
        var errors = PropertyRules.ValidateUses(
            graph,
            graph.Properties,
            PropertyCatalog.BuiltIn.ToDictionary(p => p.Id));

        Assert.Contains(errors, e => e.Contains("hull", StringComparison.Ordinal));
    }
}
