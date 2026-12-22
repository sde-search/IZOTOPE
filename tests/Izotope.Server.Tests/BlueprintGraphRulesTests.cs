using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;

namespace Izotope.Server.Tests;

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
    public void Projection_requires_a_material_with_a_positive_mass()
    {
        var graph = Sample();
        Assert.Empty(BlueprintGraphRules.Validate(graph, "Custom"));

        var def = BlueprintGraphRules.ToDefinition(CustomBlueprintId.FromName(graph.Name), "Custom", graph);
        Assert.Equal(2, def.Slots.Count);
        Assert.All(def.Slots, slot =>
        {
            Assert.Equal(SlotKind.Material, slot.Kind);
            Assert.Single(slot.AllowedLedgers);
            Assert.Equal(UInt128.One, slot.MinMass);
            Assert.Equal(UInt128.MaxValue, slot.MaxMass);
        });
        Assert.Equal(SubstanceLedgers.Bullder, def.Slots[0].AllowedLedgers[0]);
    }

    [Fact]
    public void Base_is_a_known_category_and_maps_to_base_template()
    {
        Assert.Contains("Base", BlueprintGraphRules.Categories);
        Assert.Equal(EntityTemplates.Base, BlueprintGraphRules.TemplateFor("Base"));
        Assert.Empty(BlueprintGraphRules.Validate(Sample(), "Base"));
    }

    [Fact]
    public void Roles_are_optional_but_checked_for_format_limit_and_duplicates()
    {
        var empty = Sample();
        Assert.Empty(BlueprintGraphRules.Validate(empty, "Ship"));

        var valid = WithRoles(Sample(), "player_start", "builder");
        Assert.Empty(BlueprintGraphRules.Validate(valid, "Ship"));

        var badFormat = WithRoles(Sample(), "Player Start");
        Assert.Contains(BlueprintGraphRules.Validate(badFormat, "Ship"),
            error => error.Contains("Роль", StringComparison.Ordinal));

        var duplicate = WithRoles(Sample(), "player_start", "player_start");
        Assert.Contains(BlueprintGraphRules.Validate(duplicate, "Ship"),
            error => error.Contains("повторяется", StringComparison.Ordinal));

        var tooMany = WithRoles(Sample(),
            "r1", "r2", "r3", "r4", "r5", "r6", "r7", "r8", "r9", "r10", "r11");
        Assert.Contains(BlueprintGraphRules.Validate(tooMany, "Ship"),
            error => error.Contains("10", StringComparison.Ordinal));
    }

    [Fact]
    public void Zero_mass_cell_is_rejected()
    {
        var graph = new BlueprintGraph
        {
            Name = "Пустая ячейка",
            Nodes = [new() { Id = 1, Label = "Рама", LedgerId = SubstanceLedgers.Bullder.Value }],
        };

        Assert.Contains(BlueprintGraphRules.Validate(graph, "Hull"), e => e.Contains("масса или случайная масса", StringComparison.Ordinal));
    }

    [Fact]
    public void Old_links_are_ignored_by_validation()
    {
        var graph = Sample();
        var withLinks = new BlueprintGraph
        {
            Name = graph.Name,
            Nodes = graph.Nodes,
            Links =
            [
                new() { FromNode = 1, FromCorner = "br", ToNode = 2, ToCorner = "tl" },
                new() { FromNode = 1, FromCorner = "br", ToNode = 2, ToCorner = "tr" },
            ],
        };

        Assert.Empty(BlueprintGraphRules.Validate(withLinks, "Hull"));
    }

    [Fact]
    public void Slot_node_keeps_exact_cells_and_conserves_mass()
    {
        var graph = Sample();
        var node = BlueprintGraphRules.ToSlotNode(graph, "bp_lab_sample_00000001");

        Assert.Equal("bp_lab_sample_00000001", node.BlueprintId);
        Assert.Equal(2, node.Materials.Count);
        Assert.Equal(new MaterialFill(SubstanceLedgers.Bullder, new UInt128(0, 2_500_000)), node.Materials["n1"]);
        Assert.Equal(new MaterialFill(SubstanceLedgers.Circuit, new UInt128(0, 1_000_000)), node.Materials["n2"]);

        var byLedger = BlueprintValidator.FlattenTotalMaterials(node);
        Assert.Equal(new UInt128(0, 2_500_000), byLedger[SubstanceLedgers.Bullder]);
        Assert.Equal(new UInt128(0, 1_000_000), byLedger[SubstanceLedgers.Circuit]);
        Assert.Equal(
            graph.Nodes.Aggregate(UInt128.Zero, (total, cell) => total + cell.Mass),
            byLedger.Values.Aggregate(UInt128.Zero, (total, mass) => total + mass));
    }

    [Fact]
    public void Trait_sum_follows_the_cells_and_ignores_links()
    {
        var traits = MaterialTraitRegistry.Default;
        var sum = BlueprintGraphRules.SumTraits(Sample(), traits);
        var bullder = traits.GetTraits(SubstanceLedgers.Bullder);
        var circuit = traits.GetTraits(SubstanceLedgers.Circuit);
        Assert.Equal(bullder.Density + circuit.Density, sum.Density);
        Assert.Equal(bullder.EnergyOutput + circuit.EnergyOutput, sum.EnergyOutput);
        Assert.Equal(2, sum.SlotCount);
        Assert.Equal(0, sum.LinkCount);
    }

    [Fact]
    public void Cell_mass_above_the_cap_is_rejected()
    {
        var graph = new BlueprintGraph
        {
            Name = "Слишком тяжёлая ячейка",
            Nodes =
            [
                new()
                {
                    Id = 1,
                    Label = "Рама",
                    LedgerId = SubstanceLedgers.Bullder.Value,
                    Mass = BlueprintGraphRules.MaxCellMass + UInt128.One,
                },
            ],
        };

        Assert.Contains(BlueprintGraphRules.Validate(graph, "Hull"),
            e => e.Contains("10^30", StringComparison.Ordinal));
    }

    [Fact]
    public void Slot_node_survives_json_round_trip_without_mass_loss()
    {
        var graph = Sample();
        var node = BlueprintGraphRules.ToSlotNode(graph, "bp_lab_roundtrip_0001");

        var restored = BlueprintSerializer.Deserialize(BlueprintSerializer.Serialize(node));

        Assert.NotNull(restored);
        var before = BlueprintValidator.FlattenTotalMaterials(node);
        var after = BlueprintValidator.FlattenTotalMaterials(restored!);
        Assert.Equal(before, after);
        Assert.Equal(
            graph.Nodes.Aggregate(UInt128.Zero, (total, cell) => total + cell.Mass),
            after.Values.Aggregate(UInt128.Zero, (total, mass) => total + mass));
    }

    private static BlueprintGraph WithRoles(BlueprintGraph graph, params string[] roles) => new()
    {
        Name = graph.Name,
        Nodes = graph.Nodes,
        Properties = graph.Properties,
        Roles = roles,
    };

    private static BlueprintGraph Sample() => new()
    {
        Name = "Корпус лаборатории",
        Nodes =
        [
            new() { Id = 1, Label = "Рама", LedgerId = SubstanceLedgers.Bullder.Value, Mass = new UInt128(0, 2_500_000) },
            new() { Id = 2, Label = "Логика", LedgerId = SubstanceLedgers.Circuit.Value, Mass = new UInt128(0, 1_000_000) },
        ],
        Links =
        [
            new() { FromNode = 1, FromCorner = "br", ToNode = 2, ToCorner = "tl" },
        ],
    };
}
