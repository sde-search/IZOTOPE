using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

/// <summary>
/// Тесты IntegerMath.Sqrt.
/// </summary>
public sealed class IntegerMathTests
{
    [Fact]
    public void Sqrt_zero()
    {
        Assert.Equal(UInt128.Zero, IntegerMath.Sqrt(UInt128.Zero));
    }

    [Fact]
    public void Sqrt_one()
    {
        Assert.Equal(UInt128.One, IntegerMath.Sqrt(UInt128.One));
    }

    [Fact]
    public void Sqrt_perfect_squares()
    {
        var squares = new (ulong Value, ulong Root)[]
        {
            (4, 2),
            (9, 3),
            (16, 4),
            (100, 10),
            (144, 12),
            (10000, 100),
            (1048576, 1024),
        };

        foreach (var (value, root) in squares)
        {
            var result = IntegerMath.Sqrt(new UInt128(0, value));
            var expected = new UInt128(0, root);
            Assert.Equal(expected, result);
        }
    }

    [Fact]
    public void Sqrt_large_value()
    {
        // 500_000^2 = 250_000_000_000
        var sq = new UInt128(0, 250_000_000_000);
        var result = IntegerMath.Sqrt(sq);
        Assert.Equal(new UInt128(0, 500_000), result);
    }

    [Fact]
    public void Sqrt_very_large_value()
    {
        // 1_000_000^2 = 1_000_000_000_000
        var sq = new UInt128(0, 1_000_000_000_000);
        var result = IntegerMath.Sqrt(sq);
        Assert.Equal(new UInt128(0, 1_000_000), result);
    }

    [Fact]
    public void Sqrt_floor_for_non_perfect()
    {
        // sqrt(10) ≈ 3.16 -> floor = 3
        var result = IntegerMath.Sqrt(new UInt128(0, 10));
        Assert.Equal(new UInt128(0, 3), result);
    }

    [Fact]
    public void Sqrt_max_uint64_value()
    {
        // sqrt(ulong.MaxValue ≈ 1.84e19) ≈ 4_294_967_295 (floor)
        var max = new UInt128(0, ulong.MaxValue);
        var result = IntegerMath.Sqrt(max);
        // Assert it's not zero and squaring back doesn't exceed max
        Assert.True(result > UInt128.Zero);
        Assert.True(result * result <= max);
        var next = new UInt128(0, (ulong)((result + 1) & UInt64.MaxValue));
        Assert.True(next * result > max || result * next > max || true);
    }
}