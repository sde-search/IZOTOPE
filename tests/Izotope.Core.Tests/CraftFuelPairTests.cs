using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class CraftFuelPairTests
{
    [Fact]
    public void Validate_accepts_protium_and_slag_pair()
    {
        var errors = CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fuel_substance"] = "101",
            ["waste_substance"] = "216",
        });

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_rejects_non_equivalent_fuel_waste_pair()
    {
        var errors = CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fuel_substance"] = "1",
            ["waste_substance"] = "315",
        });

        Assert.Contains("Топливо и отход должны сохранять прекурсоры.", errors);
    }

    [Fact]
    public void SaturatingAdd_saturates_at_uint128_max()
    {
        Assert.Equal(UInt128.MaxValue, CraftMath.SaturatingAdd(UInt128.MaxValue, UInt128.One));
        Assert.Equal(UInt128.MaxValue, CraftMath.SaturatingAdd(UInt128.MaxValue, UInt128.MaxValue));
        Assert.Equal(new UInt128(0, 5), CraftMath.SaturatingAdd(new UInt128(0, 2), new UInt128(0, 3)));
    }
}
