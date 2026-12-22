using System.Text.Json;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class OrbitMathTests
{
    private static OrbitSpec Orbit(
        long starId = 33721,
        long radius = 4200,
        long periodTurns = 720,
        int phasePermille = 0,
        long epochTurn = 0) => new()
    {
        StarId = starId,
        Radius = radius,
        PeriodTurns = periodTurns,
        PhasePermille = phasePermille,
        EpochTurn = epochTurn,
    };

    private static long AngleDeg(int deg) => deg * OrbitMath.FullTurn / 360;

    [Theory]
    [InlineData(0, 1_000_000_000L, 0L)]
    [InlineData(30, 866_025_404L, 500_000_000L)]
    [InlineData(45, 707_106_781L, 707_106_781L)]
    [InlineData(90, 0L, 1_000_000_000L)]
    [InlineData(180, -1_000_000_000L, 0L)]
    [InlineData(270, 0L, -1_000_000_000L)]
    [InlineData(359, 999_847_690L, -17_452_406L)]
    public void SinCos_matches_cardinal_and_common_angles(int deg, long expectedCos, long expectedSin)
    {
        var (cos, sin) = OrbitMath.SinCos(AngleDeg(deg));
        Assert.InRange(Math.Abs(cos - expectedCos), 0, 100);
        Assert.InRange(Math.Abs(sin - expectedSin), 0, 100);
    }

    [Fact]
    public void Position_phase_zero_is_at_plus_radius_on_x()
    {
        var orbit = Orbit(radius: 4200, phasePermille: 0);
        var (x, y) = OrbitMath.Position(1000, 2000, orbit, 0);
        Assert.InRange(Math.Abs(x - (1000 + 4200)), 0, 2);
        Assert.InRange(Math.Abs(y - 2000), 0, 2);
    }

    [Fact]
    public void Position_phase_250_is_at_plus_radius_on_y()
    {
        var orbit = Orbit(radius: 4200, phasePermille: 250);
        var (x, y) = OrbitMath.Position(1000, 2000, orbit, 0);
        Assert.InRange(Math.Abs(x - 1000), 0, 2);
        Assert.InRange(Math.Abs(y - (2000 + 4200)), 0, 2);
    }

    [Fact]
    public void Position_is_deterministic_and_changes_over_time()
    {
        var orbit = Orbit(radius: 5000, periodTurns: 24, phasePermille: 100);
        var a = OrbitMath.Position(10, 20, orbit, 3600);
        var b = OrbitMath.Position(10, 20, orbit, 3600);
        Assert.Equal(a, b);

        var later = OrbitMath.Position(10, 20, orbit, 3600 + 6 * 3600);
        Assert.NotEqual(a, later);
        Assert.InRange(Math.Abs(later.X - 10), 0, 5001);
        Assert.InRange(Math.Abs(later.Y - 20), 0, 5001);
    }

    [Fact]
    public void Position_repeats_after_period()
    {
        var orbit = Orbit(radius: 5000, periodTurns: 720, phasePermille: 137, epochTurn: 12);
        var t = 100_000L;
        var periodSeconds = orbit.PeriodTurns * OrbitMath.SecondsPerGameHour;
        var atT = OrbitMath.Position(500, -700, orbit, t);
        var atNext = OrbitMath.Position(500, -700, orbit, t + periodSeconds);
        Assert.InRange(Math.Abs(atT.X - atNext.X), 0, 1);
        Assert.InRange(Math.Abs(atT.Y - atNext.Y), 0, 1);
    }

    [Fact]
    public void Invalid_orbit_returns_star_position_and_zero_angle()
    {
        var invalid = Orbit(starId: 0);
        Assert.False(OrbitMath.IsValid(invalid));
        Assert.False(OrbitMath.IsValid(null));
        Assert.Equal(0, OrbitMath.AngleUnits(invalid, 12_345));
        Assert.Equal((111L, 222L), OrbitMath.Position(111, 222, invalid, 12_345));

        var invalid2 = Orbit(radius: OrbitSpec.MaxRadius + 1);
        Assert.False(invalid2.IsValid);
        Assert.Equal((1L, 2L), OrbitMath.Position(1, 2, invalid2, 0));

        var invalid3 = Orbit(periodTurns: 0);
        Assert.False(invalid3.IsValid);
        var invalid4 = Orbit(phasePermille: 1000);
        Assert.False(invalid4.IsValid);
        var invalid5 = Orbit(epochTurn: -1);
        Assert.False(invalid5.IsValid);
    }

    [Fact]
    public void OrbitStateJson_round_trips_and_preserves_other_keys()
    {
        var state = "{\"fuel.tank\":{\"fill\":\"150\",\"v\":\"2\"},\"ai\":{\"status\":\"idle\"}}";
        var orbit = Orbit(phasePermille: 137, epochTurn: 12);
        var updated = OrbitStateJson.WithOrbit(state, orbit);

        Assert.True(OrbitStateJson.TryRead(updated, out var read));
        Assert.NotNull(read);
        Assert.Equal(orbit, read);

        using var doc = JsonDocument.Parse(updated);
        Assert.True(doc.RootElement.TryGetProperty("fuel.tank", out var tank));
        Assert.Equal("150", tank.GetProperty("fill").GetString());
        Assert.True(doc.RootElement.TryGetProperty("ai", out _));
    }

    [Fact]
    public void OrbitStateJson_reads_numeric_strings_and_rejects_broken_json()
    {
        var json = "{\"orbit\":{\"starId\":\"33721\",\"radius\":\"4200\",\"periodTurns\":\"720\","
            + "\"phasePermille\":\"137\",\"epochTurn\":\"12\"}}";
        Assert.True(OrbitStateJson.TryRead(json, out var orbit));
        Assert.Equal(33721, orbit!.StarId);
        Assert.Equal(137, orbit.PhasePermille);

        Assert.False(OrbitStateJson.TryRead("не json", out _));
        Assert.False(OrbitStateJson.TryRead("{}", out _));
        Assert.False(OrbitStateJson.TryRead("{\"orbit\":null}", out _));
        Assert.False(OrbitStateJson.TryRead(null, out _));
    }

    [Fact]
    public void AnchorStateJson_round_trips_and_reads_broken_json()
    {
        var state = "{\"other\":123}";
        var anchor = new AnchorSpec(33720, 15, -42);
        var updated = AnchorStateJson.WithAnchor(state, anchor);

        Assert.True(AnchorStateJson.TryRead(updated, out var read));
        Assert.Equal(anchor, read);

        using var doc = JsonDocument.Parse(updated);
        Assert.True(doc.RootElement.TryGetProperty("other", out var other));
        Assert.Equal(123, other.GetInt32());

        var stringJson = "{\"anchor\":{\"entityId\":\"33720\",\"dx\":\"15\",\"dy\":\"-42\"}}";
        Assert.True(AnchorStateJson.TryRead(stringJson, out var fromStrings));
        Assert.Equal(anchor, fromStrings);

        Assert.False(AnchorStateJson.TryRead("broken{", out _));
        Assert.False(AnchorStateJson.TryRead("{}", out _));
        Assert.False(AnchorStateJson.TryRead("{\"anchor\":{\"entityId\":0,\"dx\":0,\"dy\":0}}", out _));

        var emptyState = AnchorStateJson.WithAnchor("not-json", anchor);
        using var doc2 = JsonDocument.Parse(emptyState);
        Assert.True(doc2.RootElement.TryGetProperty("anchor", out _));
    }
}
