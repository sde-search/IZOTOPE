using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class BlueprintGraphRulesTests
{
    [Fact]
    public void Same_name_keeps_the_same_lab_id()
    {
        var a = CustomBlueprintId.FromName("Прототип-01");
        var b = CustomBlueprintId.FromName("Прототип-01");
        Assert.Equal(a, b);
        Assert.True(CustomBlueprintId.IsLabId(a));
        Assert.False(CustomBlueprintId.IsLabId(BlueprintRegistry.ShipStarterId));
    }

    [Fact]
    public void Projection_requires_a_material_and_no_quantity()
    {
        var graph = Sample();
        Assert.Empty(BlueprintGraphRules.Validate(graph, "Custom"));

        var def = BlueprintGraphRules.ToDefinition(CustomBlueprintId.FromName(graph.Name), "Custom", graph);
        Assert.Equal(2, def.Slots.Count);
        Assert.All(def.Slots, slot =>
        {
            Assert.Equal(SlotKind.Material, slot.Kind);
            Assert.Single(slot.AllowedLedgers);
            Assert.Equal(UInt128.Zero, slot.MinMass);
            Assert.Equal(UInt128.MaxValue, slot.MaxMass);
        });
        Assert.Equal(SubstanceLedgers.Bullder, def.Slots[0].AllowedLedgers[0]);
    }

    [Fact]
    public void Occupied_corner_is_rejected()
    {
        var graph = Sample();
        var extra = graph.Links.Append(new BlueprintGraphLink
        {
            FromNode = 1,
            FromCorner = "br",
            ToNode = 2,
            ToCorner = "tr",
        }).ToList();
        var broken = new BlueprintGraph { Name = graph.Name, Nodes = graph.Nodes, Links = extra };
        Assert.Contains(BlueprintGraphRules.Validate(broken, "Hull"), e => e.Contains("угол"));
    }

    [Fact]
    public void Trait_sum_follows_the_required_substances()
    {
        var traits = MaterialTraitRegistry.Default;
        var sum = BlueprintGraphRules.SumTraits(Sample(), traits);
        var bullder = traits.GetTraits(SubstanceLedgers.Bullder);
        var circuit = traits.GetTraits(SubstanceLedgers.Circuit);
        Assert.Equal(bullder.Density + circuit.Density, sum.Density);
        Assert.Equal(bullder.EnergyOutput + circuit.EnergyOutput, sum.EnergyOutput);
        Assert.Equal(2, sum.SlotCount);
        Assert.Equal(1, sum.LinkCount);
    }

    private static BlueprintGraph Sample() => new()
    {
        Name = "Корпус лаборатории",
        Nodes =
        [
            new() { Id = 1, Label = "Рама", LedgerId = SubstanceLedgers.Bullder.Value, X = 0, Y = 0 },
            new() { Id = 2, Label = "Логика", LedgerId = SubstanceLedgers.Circuit.Value, X = 160, Y = 0 },
        ],
        Links =
        [
            new() { FromNode = 1, FromCorner = "br", ToNode = 2, ToCorner = "tl" },
        ],
    };
}
