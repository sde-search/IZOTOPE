using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class ModuleMountMathTests
{
    [Fact]
    public void Mount_range_uses_integer_distance_squared()
    {
        Assert.True(ModuleMountMath.IsWithinMountRange(0, 0, 3000, 4000, 5000));
        Assert.False(ModuleMountMath.IsWithinMountRange(0, 0, 3001, 4000, 5000));
        Assert.False(ModuleMountMath.IsWithinMountRange(0, 0, 0, 0, -1));
        Assert.Equal(new UInt128(0, 5000), ModuleMountMath.ComputeDistance(0, 0, 3000, 4000));
        Assert.Equal(new UInt128(0, 0), ModuleMountMath.ComputeDistance(7, 8, 7, 8));
    }

    [Fact]
    public void Limits_are_stable()
    {
        Assert.Equal(5_000, ModuleMountMath.DefaultMountRadius);
        Assert.Equal(6, ModuleMountMath.MaxMountedModulesPerShip);
    }
}
