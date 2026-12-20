using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class MiningSubstancesTests
{
    [Fact]
    public void Allowed_contains_only_own_tier_and_excludes_slag()
    {
        Assert.Equal(12, MiningSubstances.Allowed(1).Count);
        Assert.Contains(SubstanceLedgers.Protium, MiningSubstances.Allowed(1));
        Assert.Contains(SubstanceLedgers.Xenium, MiningSubstances.Allowed(1));

        Assert.Equal(15, MiningSubstances.Allowed(2).Count);
        Assert.Contains(SubstanceLedgers.Bullder, MiningSubstances.Allowed(2));
        Assert.Contains(SubstanceLedgers.HyperFuel, MiningSubstances.Allowed(2));
        Assert.DoesNotContain(SubstanceLedgers.Slag, MiningSubstances.Allowed(2));

        Assert.Equal(22, MiningSubstances.Allowed(3).Count);
        Assert.Contains(SubstanceLedgers.SolarCore, MiningSubstances.Allowed(3));
        Assert.Contains(SubstanceLedgers.EntropyShard, MiningSubstances.Allowed(3));
    }

    [Fact]
    public void IsAllowed_rejects_foreign_tier_unknown_slag_and_tier_zero()
    {
        Assert.True(MiningSubstances.IsAllowed(1, SubstanceLedgers.Protium));
        Assert.False(MiningSubstances.IsAllowed(1, SubstanceLedgers.Helios));
        Assert.False(MiningSubstances.IsAllowed(2, SubstanceLedgers.Slag));
        Assert.False(MiningSubstances.IsAllowed(2, SubstanceLedgers.Protium));
        Assert.False(MiningSubstances.IsAllowed(3, SubstanceLedgers.Anchor));
        Assert.False(MiningSubstances.IsAllowed(1, new LedgerId(999)));
        Assert.False(MiningSubstances.IsAllowed(0, SubstanceLedgers.Protium));
        Assert.Throws<ArgumentOutOfRangeException>(() => MiningSubstances.Allowed(4));
    }

    [Fact]
    public void ResolveSelected_returns_null_for_missing_foreign_or_slag()
    {
        Assert.Null(MiningSubstances.ResolveSelected(1, null));
        Assert.Equal(
            SubstanceLedgers.Protium,
            MiningSubstances.ResolveSelected(1, SubstanceLedgers.Protium.Value));
        Assert.Null(MiningSubstances.ResolveSelected(1, SubstanceLedgers.Helios.Value));
        Assert.Null(MiningSubstances.ResolveSelected(2, SubstanceLedgers.Slag.Value));
        Assert.Equal(
            SubstanceLedgers.TachyonCondensate,
            MiningSubstances.ResolveSelected(3, SubstanceLedgers.TachyonCondensate.Value));
    }

    [Fact]
    public void TryTierOf_accepts_only_allowed_substances_and_rejects_slag_t0_and_unknown()
    {
        Assert.True(MiningSubstances.TryTierOf(101, out var tier1));
        Assert.Equal(1, tier1);
        Assert.True(MiningSubstances.TryTierOf(206, out var tier2));
        Assert.Equal(2, tier2);
        Assert.False(MiningSubstances.TryTierOf(216, out _));
        Assert.False(MiningSubstances.TryTierOf(1, out _));
        Assert.False(MiningSubstances.TryTierOf(999, out _));
    }

    [Fact]
    public void TryTierOfKey_normalizes_reader_and_detects_mining_tiers()
    {
        Assert.True(MiningSubstances.TryTierOfKey(" MINING.T2 ", out var tier, out var key));
        Assert.Equal(2, tier);
        Assert.Equal("mining.t2", key);

        Assert.False(MiningSubstances.TryTierOfKey("mining", out _, out _));
        Assert.False(MiningSubstances.TryTierOfKey("mining.t4", out _, out _));
    }

    [Fact]
    public void Slag_cannot_be_a_property_target_through_any_cell()
    {
        Assert.Equal(
            0,
            Izotope.Core.Simulation.SubstanceComposition.FeedSharePermille(
                SubstanceLedgers.SolarCore, SubstanceLedgers.Slag));
        Assert.Equal(
            0,
            Izotope.Core.Simulation.SubstanceComposition.FeedSharePermille(
                SubstanceLedgers.Slag, SubstanceLedgers.Slag));
    }
}
