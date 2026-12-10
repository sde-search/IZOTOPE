namespace Izotope.Core.Mechanics;

/// <summary>Значение по весам.</summary>
public sealed class WeightedRandomRule : IRandomRule
{
    public string Key => "weighted";

    public IReadOnlyList<string> Validate(RandomSpec spec)
    {
        var errors = new List<string>();
        if (spec.Values.Count == 0)
            errors.Add("Случайная масса: нужен хотя бы один вариант.");
        if (spec.Values.Any(value => value.Weight == UInt128.Zero))
            errors.Add("Случайная масса: вес должен быть больше нуля.");
        return errors;
    }

    public UInt128 Roll(RandomSpec spec, UInt128 seed)
    {
        var total = UInt128.Zero;
        foreach (var value in spec.Values)
            total += value.Weight;
        var point = seed % total;
        var cursor = UInt128.Zero;
        foreach (var value in spec.Values)
        {
            cursor += value.Weight;
            if (point < cursor)
                return value.Value;
        }

        return spec.Values[^1].Value;
    }
}
