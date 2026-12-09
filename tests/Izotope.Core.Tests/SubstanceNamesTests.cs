using Izotope.Core.Constants;
using Xunit;

namespace Izotope.Core.Tests;

public class SubstanceNamesTests
{
    [Fact]
    public void Every_registered_substance_has_a_tier_prefix_in_its_name()
    {
        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            var tier = SubstanceNames.TierOf(id);
            Assert.InRange(tier, 0, 3);

            var name = SubstanceNames.GetName(id);
            Assert.StartsWith($"T{tier}_", name);
            Assert.True(name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'), name);
            Assert.Equal(tier, SubstanceNames.TierOf(id));
        }
    }

    [Fact]
    public void GetName_matches_the_agreed_registry_spelling()
    {
        Assert.Equal("T0_Anchor", SubstanceNames.GetName(SubstanceLedgers.Anchor));
        Assert.Equal("T1_Protium", SubstanceNames.GetName(SubstanceLedgers.Protium));
        Assert.Equal("T2_Bullder", SubstanceNames.GetName(SubstanceLedgers.Bullder));
        Assert.Equal("T2_Slag", SubstanceNames.GetName(SubstanceLedgers.Slag));
        Assert.Equal("T3_EntropyShard", SubstanceNames.GetName(SubstanceLedgers.EntropyShard));
    }

    [Fact]
    public void CompoundName_strips_the_three_character_tier_prefix()
    {
        Assert.Equal("Protium", SubstanceNames.CompoundName(SubstanceLedgers.Protium));
        Assert.Equal("QuantumLens", SubstanceNames.CompoundName(SubstanceLedgers.QuantumLens));
        Assert.Equal("SolarCore", SubstanceNames.CompoundName(SubstanceLedgers.SolarCore));
        Assert.Equal("Anchor", SubstanceNames.CompoundName(SubstanceLedgers.Anchor));
    }

    [Fact]
    public void PrecursorName_has_no_prefix()
    {
        Assert.Equal("Impulse", SubstanceNames.PrecursorName(SubstanceLedgers.Impulse));
        Assert.Equal("Anomaly", SubstanceNames.PrecursorName(SubstanceLedgers.Anomaly));
    }

    [Fact]
    public void TierOf_returns_minus_one_for_unknown_ledgers()
    {
        Assert.Equal(-1, SubstanceNames.TierOf(new LedgerId(0)));
        Assert.Equal(-1, SubstanceNames.TierOf(new LedgerId(99)));
        Assert.Equal(-1, SubstanceNames.TierOf(new LedgerId(400)));
        Assert.Equal("?99", SubstanceNames.GetName(new LedgerId(99)));
    }

    [Fact]
    public void Out_of_range_ledger_has_no_tier_prefix()
    {
        Assert.Equal("?9", SubstanceNames.GetName(new LedgerId(9)));
        Assert.Equal("?113", SubstanceNames.GetName(new LedgerId(113)));
        Assert.Equal("?217", SubstanceNames.GetName(new LedgerId(217)));
        Assert.Equal("?400", SubstanceNames.GetName(new LedgerId(400)));
    }
}
