namespace Izotope.Core.Mechanics;

/// <summary>Единая точка броска RandomSpec.</summary>
public interface IRandomizer
{
    UInt128 Roll(RandomSpec spec, UInt128 seed);
}
