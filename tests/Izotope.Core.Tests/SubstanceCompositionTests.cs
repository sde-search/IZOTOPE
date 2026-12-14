using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public class SubstanceCompositionTests
{
    [Fact]
    public void Pure_precursor_is_the_whole_substance()
    {
        Assert.Equal(SubstanceComposition.ShareScale,
            SubstanceComposition.SharePermille(SubstanceLedgers.Protium, SubstanceLedgers.Protium));
    }

    [Fact]
    public void Helios_contains_thirty_percent_of_protium()
    {
        // 206 = 5 Plasmite + 3 Protium + 2 Isotope, выход 10 → 3 × 1000 / 10 = 300.
        Assert.Equal(300,
            SubstanceComposition.SharePermille(SubstanceLedgers.Helios, SubstanceLedgers.Protium));
        Assert.True(SubstanceComposition.Contains(SubstanceLedgers.Helios, SubstanceLedgers.Protium));
    }

    [Fact]
    public void Substance_without_the_target_gives_zero()
    {
        Assert.Equal(0,
            SubstanceComposition.SharePermille(SubstanceLedgers.Helios, SubstanceLedgers.Xenium));
        Assert.False(SubstanceComposition.Contains(SubstanceLedgers.Helios, SubstanceLedgers.Xenium));
    }

    [Fact]
    public void Target_of_a_higher_tier_is_also_found()
    {
        // 301 = 70 Helios + 20 RadCore + 10 Supercond, выход 100 → 70 × 1000 / 100 = 700.
        Assert.Equal(700,
            SubstanceComposition.SharePermille(SubstanceLedgers.SolarCore, SubstanceLedgers.Helios));
    }

    [Fact]
    public void Threshold_is_one_percent()
    {
        Assert.False(SubstanceComposition.PassesThreshold(9));
        Assert.True(SubstanceComposition.PassesThreshold(SubstanceComposition.MinimumSharePermille));
        Assert.True(SubstanceComposition.PassesThreshold(11));
    }

    [Fact]
    public void Real_sub_threshold_shares_are_below_one_percent()
    {
        Assert.Equal(5, SubstanceComposition.SharePermille(SubstanceLedgers.IronVeins, SubstanceLedgers.Anomaly));
        Assert.Equal(8, SubstanceComposition.SharePermille(SubstanceLedgers.StormAmmonia, SubstanceLedgers.Signal));
        Assert.Equal(9, SubstanceComposition.SharePermille(SubstanceLedgers.FertileSilt, SubstanceLedgers.Decay));

        Assert.False(SubstanceComposition.Contains(SubstanceLedgers.IronVeins, SubstanceLedgers.Anomaly));
        Assert.False(SubstanceComposition.Contains(SubstanceLedgers.StormAmmonia, SubstanceLedgers.Signal));
        Assert.False(SubstanceComposition.Contains(SubstanceLedgers.FertileSilt, SubstanceLedgers.Decay));
    }

    [Fact]
    public void Slag_keeps_its_recipe_but_does_not_feed_a_property()
    {
        Assert.Equal(SubstanceComposition.ShareScale,
            SubstanceComposition.SharePermille(SubstanceLedgers.Slag, SubstanceLedgers.Protium));
        Assert.Equal(0,
            SubstanceComposition.FeedSharePermille(SubstanceLedgers.Slag, SubstanceLedgers.Protium));
        Assert.Equal(0,
            SubstanceComposition.FeedSharePermille(SubstanceLedgers.Slag, SubstanceLedgers.Slag));
        Assert.False(SubstanceComposition.Feeds(SubstanceLedgers.Slag, SubstanceLedgers.Protium));
        Assert.False(SubstanceComposition.IsSpendableMaterial(SubstanceLedgers.Slag));
        Assert.True(SubstanceComposition.Feeds(SubstanceLedgers.Helios, SubstanceLedgers.Protium));
    }

    [Fact]
    public void Nested_shares_through_two_tiers_are_exact()
    {
        Assert.Equal(210,
            SubstanceComposition.SharePermille(SubstanceLedgers.SolarCore, SubstanceLedgers.Protium));
        Assert.Equal(200,
            SubstanceComposition.SharePermille(SubstanceLedgers.SolarCore, SubstanceLedgers.RadCore));
    }
}
