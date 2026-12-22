using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>Проверка и детерминированный выбор случайного вещества ячейки чертежа.</summary>
public static class RandomSubstanceRules
{
    public const string ChoiceRule = "choice";
    public const string WeightedRule = "weighted";

    private static readonly HashSet<uint> KnownLedgers =
        SubstanceLedgers.AllSubstances.Select(substance => substance.Value).ToHashSet();

    public static IReadOnlyList<string> Validate(RandomSubstanceSpec? spec)
    {
        var errors = new List<string>();
        if (spec == null)
        {
            errors.Add("Случайное вещество не задано.");
            return errors;
        }

        if (!string.Equals(spec.Rule, ChoiceRule, StringComparison.Ordinal)
            && !string.Equals(spec.Rule, WeightedRule, StringComparison.Ordinal))
        {
            errors.Add($"Неизвестное правило выбора вещества «{spec.Rule}»: допустимо choice или weighted.");
        }

        var options = spec.Options;
        if (options == null || options.Count == 0)
        {
            errors.Add("Нужен хотя бы один вариант вещества.");
            return errors;
        }

        var seen = new HashSet<uint>();
        foreach (var option in options)
        {
            if (option == null)
            {
                errors.Add("Вариант вещества не может быть пустым.");
                continue;
            }

            if (!KnownLedgers.Contains(option.LedgerId))
                errors.Add($"Вещество {option.LedgerId} не из реестра 58.");
            else if (!seen.Add(option.LedgerId))
                errors.Add($"Вещество {option.LedgerId} повторяется в вариантах.");

            if (option.Weight == UInt128.Zero)
                errors.Add($"Вес вещества {option.LedgerId} должен быть больше нуля.");
        }

        return errors;
    }

    /// <summary>
    /// Детерминированный выбор вещества по seed: choice — равновероятно по числу вариантов,
    /// weighted — пропорционально весам (кумулятивно).
    /// </summary>
    public static uint Choose(RandomSubstanceSpec spec, UInt128 seed)
    {
        var errors = Validate(spec);
        if (errors.Count > 0)
            throw new ArgumentException(errors[0], nameof(spec));

        if (string.Equals(spec.Rule, ChoiceRule, StringComparison.Ordinal))
        {
            var index = (int)(seed % (uint)spec.Options.Count);
            return spec.Options[index].LedgerId;
        }

        var total = UInt128.Zero;
        foreach (var option in spec.Options)
            total = checked(total + option.Weight);

        var pick = seed % total;
        var cumulative = UInt128.Zero;
        foreach (var option in spec.Options)
        {
            cumulative = checked(cumulative + option.Weight);
            if (pick < cumulative)
                return option.LedgerId;
        }

        return spec.Options[^1].LedgerId;
    }
}
