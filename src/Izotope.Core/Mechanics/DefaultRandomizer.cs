namespace Izotope.Core.Mechanics;

/// <summary>Штатный целочисленный randomizer.</summary>
public sealed class DefaultRandomizer : IRandomizer
{
    public UInt128 Roll(RandomSpec spec, UInt128 seed) => Randomizer.Roll(spec, seed);
}
