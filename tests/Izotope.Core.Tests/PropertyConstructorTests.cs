using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class PropertyConstructorTests
{
    private static GameProperty SpeedOnProtium() => new()
    {
        Id = "prop_speed",
        Title = "Скорость",
        Substances = [SubstanceLedgers.Protium],
    };

    private static BlueprintGraph GraphWith(uint ledgerId, UInt128? mass = null) => new()
    {
        Name = "Чертёж",
        Nodes = [new() { Id = 1, Label = "Ячейка", LedgerId = ledgerId, Mass = mass ?? new UInt128(0, 1_000) }],
        Properties = [new() { PropertyId = "prop_speed" }],
    };

    [Fact]
    public void Property_without_substances_fails_validation()
    {
        var errors = PropertyRules.ValidateDraft("Прочность", [], "");

        Assert.Contains(errors, e => e.Contains("веществ", StringComparison.Ordinal));
    }

    [Fact]
    public void Property_rejects_duplicate_and_unknown_substances()
    {
        var errors = PropertyRules.ValidateDraft(
            "Прочность",
            [SubstanceLedgers.Protium, SubstanceLedgers.Protium, new LedgerId(999)],
            "");

        Assert.Contains(errors, e => e.Contains("дважды", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("999", StringComparison.Ordinal));
    }

    [Fact]
    public void Property_on_protium_finds_the_protium_cell()
    {
        var property = SpeedOnProtium();
        var graph = GraphWith(SubstanceLedgers.Protium.Value);
        var catalog = new Dictionary<string, GameProperty> { [property.Id] = property };

        Assert.Empty(PropertyRules.ValidateUses(graph, graph.Properties, catalog));
        Assert.Equal(1, PropertyValue.AmountOf(graph, property));
    }

    [Fact]
    public void Blueprint_without_the_property_substance_reports_missing_cell()
    {
        var property = SpeedOnProtium();
        var graph = GraphWith(SubstanceLedgers.Anchor.Value);
        var catalog = new Dictionary<string, GameProperty> { [property.Id] = property };

        var errors = PropertyRules.ValidateUses(graph, graph.Properties, catalog);

        Assert.Contains(errors, e =>
            e.Contains("нет ячейки", StringComparison.Ordinal)
            && e.Contains("compound00", StringComparison.Ordinal));
    }

    [Fact]
    public void Zero_mass_cell_does_not_satisfy_the_property()
    {
        var property = SpeedOnProtium();
        var graph = GraphWith(SubstanceLedgers.Protium.Value, UInt128.Zero);
        var catalog = new Dictionary<string, GameProperty> { [property.Id] = property };

        var errors = PropertyRules.ValidateUses(graph, graph.Properties, catalog);

        Assert.Contains(errors, e => e.Contains("содержащей", StringComparison.Ordinal));
        Assert.Equal(0, PropertyValue.AmountOf(graph, property));
    }

    [Fact]
    public void Helios_cell_feeds_speed_by_thirty_percent()
    {
        var property = SpeedOnProtium();
        var graph = GraphWith(SubstanceLedgers.Helios.Value, new UInt128(0, 1_000));
        var catalog = new Dictionary<string, GameProperty> { [property.Id] = property };

        Assert.Empty(PropertyRules.ValidateUses(graph, graph.Properties, catalog));
        Assert.Equal(1, PropertyValue.AmountOf(graph, property));
        Assert.Equal(new UInt128(0, 300), PropertyValue.UsefulMass(graph, property));
        Assert.Equal(new UInt128(0, 1_000), PropertyValue.CellsMass(graph, property));
        Assert.Equal(300, PropertyValue.EfficiencyPermille(graph, property));

        var inert = PropertyValue.CellsMass(graph, property) - PropertyValue.UsefulMass(graph, property);
        Assert.Equal(new UInt128(0, 700), inert);
        Assert.Equal(PropertyValue.CellsMass(graph, property),
            PropertyValue.UsefulMass(graph, property) + inert);
    }

    [Fact]
    public void Property_with_two_substances_needs_each_of_them()
    {
        var property = new GameProperty
        {
            Id = "prop_both",
            Title = "Протий и ксениум",
            Substances = [SubstanceLedgers.Protium, SubstanceLedgers.Xenium],
        };
        var graph = GraphWith(SubstanceLedgers.Helios.Value, new UInt128(0, 1_000));
        graph = new BlueprintGraph
        {
            Name = graph.Name,
            Nodes = graph.Nodes,
            Properties = [new() { PropertyId = property.Id }],
        };
        var catalog = new Dictionary<string, GameProperty> { [property.Id] = property };

        var errors = PropertyRules.ValidateUses(graph, graph.Properties, catalog);

        Assert.Contains(errors, e =>
            e.Contains("содержащей", StringComparison.Ordinal)
            && e.Contains("compound11", StringComparison.Ordinal));
    }

    [Fact]
    public void Built_in_speed_points_to_protium()
    {
        var speed = PropertyCatalog.Examples.Single(p => p.Id == "speed");

        Assert.Equal(SubstanceLedgers.Protium, Assert.Single(speed.Substances));
    }

    [Fact]
    public void With_replaces_reader_and_keeps_id()
    {
        var speed = PropertyCatalog.Examples.Single(p => p.Id == "speed");
        var edited = speed.With("Разгон", [SubstanceLedgers.Anchor], "boost");

        Assert.Equal("speed", edited.Id);
        Assert.Equal("boost", edited.Reader);
        Assert.Equal("Разгон", edited.Title);
        Assert.Equal(SubstanceLedgers.Anchor, Assert.Single(edited.Substances));
    }
}
