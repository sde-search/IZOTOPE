namespace Izotope.Core.Mechanics;

/// <summary>Равновероятный выбор из списка.</summary>
public sealed class ChoiceRandomRule : IRandomRule
{
    public string Key => "choice";

    public IReadOnlyList<string> Validate(RandomSpec spec) =>
        spec.Values.Count == 0
            ? ["Случайная масса: нужен хотя бы один вариант."]
            : [];

    public UInt128 Roll(RandomSpec spec, UInt128 seed) =>
        spec.Values[(int)(seed % (UInt128)spec.Values.Count)].Value;
}
