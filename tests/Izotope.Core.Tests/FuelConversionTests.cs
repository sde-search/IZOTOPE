using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class FuelConversionTests
{
    [Fact]
    public void SameEntity_builds_convert_effect()
    {
        var effect = FuelConversion.SameEntity(
            new EntityId(10),
            SubstanceLedgers.Protium,
            SubstanceLedgers.Slag,
            410,
            "turn:100:10:flight-burn");

        Assert.Equal(new EntityId(10), effect.Entity);
        Assert.Equal(SubstanceLedgers.Protium, effect.From);
        Assert.Equal(SubstanceLedgers.Slag, effect.To);
        Assert.Equal((UInt128)410, effect.Amount);
        Assert.Equal("turn:100:10:flight-burn", effect.IdempotencyKey);
    }
}
