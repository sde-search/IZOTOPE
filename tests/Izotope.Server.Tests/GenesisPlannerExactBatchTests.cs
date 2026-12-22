using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;

namespace Izotope.Server.Tests;

public sealed class GenesisPlannerExactBatchTests
{
    [Fact]
    public void Compound_204_amount_not_multiple_of_recipe_output_keeps_conservation()
    {
        var raw = UInt128.Parse("986076300973431625");
        var bodies = new List<(EntityId, IReadOnlyDictionary<LedgerId, UInt128>)>
        {
            (new EntityId(1), new Dictionary<LedgerId, UInt128> { [new LedgerId(204)] = raw }),
        };

        var plan = GenesisSynthesisPlanner.Build(bodies, []);

        var mintedTier2 = plan.MintToEntity
            .Where(item => SubstanceLedgers.GetTier(item.Substance) == 2)
            .Aggregate(UInt128.Zero, (sum, item) => sum + item.Amount)
            + plan.MintToFreeSpace
                .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 2)
                .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
        Assert.Equal(raw, mintedTier2);

        var vaultTier1 = plan.ToVault
            .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 1)
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
        Assert.Equal(mintedTier2, vaultTier1);

        var mintedTier1 = plan.MintToFreeSpace
            .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 1)
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
        var vaultTier0 = plan.ToVault
            .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 0)
            .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
        Assert.Equal(mintedTier1, vaultTier0);

        var emittedTier0 = plan.Emission.Values.Aggregate(UInt128.Zero, (sum, value) => sum + value);
        var usedTier0 = vaultTier0 + plan.Entropy.Values.Aggregate(UInt128.Zero, (sum, value) => sum + value);
        Assert.Equal(emittedTier0, usedTier0);
    }

    [Fact]
    public void Batch_aligned_entity_share_survives_fractional_other_demand()
    {
        var bodies = new List<(EntityId, IReadOnlyDictionary<LedgerId, UInt128>)>
        {
            (new EntityId(1), new Dictionary<LedgerId, UInt128> { [new LedgerId(107)] = UInt128.Parse("100") }),
            (new EntityId(2), new Dictionary<LedgerId, UInt128> { [new LedgerId(107)] = UInt128.Parse("100") }),
            (new EntityId(3), new Dictionary<LedgerId, UInt128> { [new LedgerId(107)] = UInt128.Parse("170000000000000007") }),
        };

        var plan = GenesisSynthesisPlanner.Build(bodies, []);

        var minted = plan.MintToEntity
            .Where(item => item.Substance == new LedgerId(107))
            .ToDictionary(item => item.EntityId.Value, item => item.Amount);
        Assert.Equal(UInt128.Parse("100"), minted[1]);
        Assert.Equal(UInt128.Parse("100"), minted[2]);
        Assert.True(minted[3] > UInt128.Zero);
    }
}
