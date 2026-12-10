namespace Izotope.Core.Mechanics;

/// <summary>Целое значение от min до max с шагом step.</summary>
public sealed class RangeRandomRule : IRandomRule
{
    public string Key => "range";

    public IReadOnlyList<string> Validate(RandomSpec spec)
    {
        var errors = new List<string>();
        if (spec.Max < spec.Min)
            errors.Add("Случайная масса: max меньше min.");
        if (spec.Step == UInt128.Zero)
            errors.Add("Случайная масса: шаг должен быть больше нуля.");
        return errors;
    }

    public UInt128 Roll(RandomSpec spec, UInt128 seed)
    {
        var steps = (spec.Max - spec.Min) / spec.Step + UInt128.One;
        return spec.Min + (seed % steps) * spec.Step;
    }
}
