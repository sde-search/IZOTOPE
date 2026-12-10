namespace Izotope.Core.Mechanics;

/// <summary>Реестр правил случайных значений.</summary>
public static class RandomRules
{
    private static readonly IReadOnlyDictionary<string, IRandomRule> Rules =
        new IRandomRule[] { new RangeRandomRule(), new WeightedRandomRule(), new ChoiceRandomRule() }
            .ToDictionary(rule => rule.Key, StringComparer.Ordinal);

    public static IRandomRule? Find(string? key) =>
        key != null && Rules.TryGetValue(key, out var rule) ? rule : null;

    public static IReadOnlyList<string> Validate(RandomSpec spec)
    {
        var rule = Find(spec.Rule);
        return rule == null
            ? [$"Неизвестное правило случайности «{spec.Rule}»."]
            : rule.Validate(spec);
    }
}
