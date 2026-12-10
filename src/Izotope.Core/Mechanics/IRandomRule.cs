namespace Izotope.Core.Mechanics;

/// <summary>Правило случайного значения: проверка и бросок по seed.</summary>
public interface IRandomRule
{
    string Key { get; }
    IReadOnlyList<string> Validate(RandomSpec spec);
    UInt128 Roll(RandomSpec spec, UInt128 seed);
}
