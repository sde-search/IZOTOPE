namespace Izotope.Core.Mechanics;

/// <summary>Единая точка броска случайного значения.</summary>
public static class Randomizer
{
    public static readonly IRandomizer Default = new DefaultRandomizer();

    public static UInt128 Roll(RandomSpec spec, UInt128 seed)
    {
        var errors = RandomRules.Validate(spec);
        if (errors.Count > 0)
            throw new ArgumentException(errors[0], nameof(spec));
        return RandomRules.Find(spec.Rule)!.Roll(spec, seed);
    }
}
