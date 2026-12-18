using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class CraftPlacementTests
{
    [Fact]
    public void NearestFree_returns_center_when_not_skipped_and_free()
    {
        var point = CraftPlacement.NearestFree(10, 20, skipCenter: false, (_, _) => false);

        Assert.Equal((10L, 20L), point);
    }

    [Fact]
    public void NearestFree_deterministic_tie_break_order_is_documented()
    {
        // Порядок внутри кольца r=1: (dx²+dy², |dx|, |dy|, dx, dy).
        var blocked = new HashSet<(long X, long Y)>();
        bool IsBlocked(long x, long y) => blocked.Contains((x, y));

        var expected = new (long X, long Y)[]
        {
            (0, -1), (0, 1), (-1, 0), (1, 0),
            (-1, -1), (-1, 1), (1, -1), (1, 1),
        };

        foreach (var point in expected)
        {
            var found = CraftPlacement.NearestFree(0, 0, skipCenter: true, IsBlocked);
            Assert.Equal(point, found);
            Assert.Equal(found, CraftPlacement.NearestFree(0, 0, skipCenter: true, IsBlocked));
            blocked.Add(point);
        }
    }

    [Fact]
    public void NearestFree_skips_center_and_occupied_points()
    {
        var point = CraftPlacement.NearestFree(
            10,
            20,
            skipCenter: true,
            (x, y) => (x, y) is (10, 20) or (10, 19));

        Assert.Equal((10L, 21L), point);
    }

    [Fact]
    public void NearestFree_moves_to_next_chebyshev_ring_when_inner_ring_is_blocked()
    {
        var point = CraftPlacement.NearestFree(
            0,
            0,
            skipCenter: true,
            (x, y) => Math.Max(Math.Abs(x), Math.Abs(y)) <= 1);

        Assert.Equal((0L, -2L), point);
    }

    [Fact]
    public void NearestFree_throws_when_no_free_point_within_max_radius()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            CraftPlacement.NearestFree(0, 0, skipCenter: true, (_, _) => true, maxRadius: 2));

        Assert.Equal("Нет свободной точки рядом со станцией.", error.Message);

        Assert.Throws<InvalidOperationException>(() =>
            CraftPlacement.NearestFree(0, 0, skipCenter: true, (_, _) => false, maxRadius: 0));
    }

    [Fact]
    public void NearestFree_skips_offsets_that_overflow_coordinates()
    {
        var point = CraftPlacement.NearestFree(
            long.MaxValue,
            long.MinValue,
            skipCenter: true,
            (_, _) => false);

        Assert.Equal((long.MaxValue, long.MinValue + 1), point);
    }
}
