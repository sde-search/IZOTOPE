using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public class FuelEntropyRemainderTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"fuel":"oops"}""")]
    [InlineData("""{"other":{"remainderPermille":500,"lastTurn":3}}""")]
    public void Empty_or_broken_json_gives_default(string? json)
    {
        Assert.Equal(default, FuelEntropyRemainder.FromStateJson(json));
    }

    [Fact]
    public void Accumulates_remainders_and_emits_dust_when_reaching_1000()
    {
        var state = default(FuelEntropyRemainder);

        (state, var dust1) = state.Accrue(new UInt128(0, 300), 1);
        Assert.Equal(new FuelEntropyRemainder(300, 1), state);
        Assert.Equal(UInt128.Zero, dust1);

        (state, var dust2) = state.Accrue(new UInt128(0, 300), 2);
        Assert.Equal(new FuelEntropyRemainder(600, 2), state);
        Assert.Equal(UInt128.Zero, dust2);

        (state, var dust3) = state.Accrue(new UInt128(0, 300), 3);
        Assert.Equal(new FuelEntropyRemainder(900, 3), state);
        Assert.Equal(UInt128.Zero, dust3);

        (state, var dust4) = state.Accrue(new UInt128(0, 300), 4);
        Assert.Equal(new FuelEntropyRemainder(200, 4), state);
        Assert.Equal(UInt128.One, dust4);
    }

    [Fact]
    public void Same_turn_repeat_does_not_add_remainder()
    {
        var state = new FuelEntropyRemainder(900, 3);

        (state, var dust) = state.Accrue(new UInt128(0, 300), 4);
        Assert.Equal(new FuelEntropyRemainder(200, 4), state);
        Assert.Equal(UInt128.One, dust);

        var (again, repeatedDust) = state.Accrue(new UInt128(0, 300), 4);
        Assert.Equal(state, again);
        Assert.Equal(UInt128.Zero, repeatedDust);

        var (withOther, otherDust) = again.Accrue(new UInt128(0, 100), 4);
        Assert.Equal(again, withOther);
        Assert.Equal(UInt128.Zero, otherDust);

        var (nextTurn, nextDust) = withOther.Accrue(new UInt128(0, 300), 5);
        Assert.Equal(new FuelEntropyRemainder(500, 5), nextTurn);
        Assert.Equal(UInt128.Zero, nextDust);
    }

    [Fact]
    public void State_json_parses_and_round_trips_with_ToJson()
    {
        var original = new FuelEntropyRemainder(200, 7);
        var fullStateJson = $$"""{"{{FuelEntropyRemainder.StateKey}}":{{original.ToJson()}}}""";

        var parsed = FuelEntropyRemainder.FromStateJson(fullStateJson);
        Assert.Equal(original, parsed);
        Assert.Equal(original, FuelEntropyRemainder.FromStateJson(fullStateJson));

        var withoutTurn = new FuelEntropyRemainder(450, null);
        var noTurnJson = $$"""{"{{FuelEntropyRemainder.StateKey}}":{{withoutTurn.ToJson()}}}""";
        Assert.Equal(withoutTurn, FuelEntropyRemainder.FromStateJson(noTurnJson));
    }

    [Fact]
    public void Out_of_range_permille_is_clamped()
    {
        var key = FuelEntropyRemainder.StateKey;
        var high = FuelEntropyRemainder.FromStateJson(
            "{\"" + key + "\":{\"remainderPermille\":99999,\"lastTurn\":2}}");
        Assert.Equal(new FuelEntropyRemainder(999, 2), high);

        var low = FuelEntropyRemainder.FromStateJson(
            "{\"" + key + "\":{\"remainderPermille\":-50,\"lastTurn\":2}}");
        Assert.Equal(new FuelEntropyRemainder(0, 2), low);
    }
}
