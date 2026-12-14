using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class EntityCellPlacementTests
{
    [Fact]
    public void Mass_lands_on_cell_ids_and_sums_to_the_input()
    {
        var cells = new BlueprintCellRef[]
        {
            new(1, SubstanceLedgers.Protium, new UInt128(0, 1)),
            new(2, SubstanceLedgers.Protium, new UInt128(0, 3)),
            new(4, SubstanceLedgers.Bullder, new UInt128(0, 10)),
        };
        var mass = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = new UInt128(0, 100),
            [SubstanceLedgers.Bullder] = new UInt128(0, 40),
        };

        var node = EntityCellPlacement.Place("bp_lab", cells, mass);

        Assert.Equal(new UInt128(0, 25), node.Materials["n1"].Mass);
        Assert.Equal(new UInt128(0, 75), node.Materials["n2"].Mass);
        Assert.Equal(new UInt128(0, 40), node.Materials["n4"].Mass);
        var sum = UInt128.Zero;
        foreach (var fill in node.Materials.Values)
            sum += fill.Mass;
        Assert.Equal(new UInt128(0, 140), sum);
    }

    [Fact]
    public void Missing_cell_does_not_invent_mass()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            EntityCellPlacement.Place(
                "bp_lab",
                [new BlueprintCellRef(1, SubstanceLedgers.Protium, UInt128.One)],
                new Dictionary<LedgerId, UInt128>
                {
                    [SubstanceLedgers.Bullder] = UInt128.One,
                }));

        Assert.Contains(SubstanceLedgers.Bullder.Value.ToString(), error.Message, StringComparison.Ordinal);
        Assert.Contains("no cell", error.Message, StringComparison.Ordinal);
    }
}
