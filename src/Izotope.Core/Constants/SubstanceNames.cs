using System.Collections.Immutable;

namespace Izotope.Core.Constants;

/// <summary>
/// Имена 58 веществ: тировый префикс <c>T0_</c>…<c>T3_</c> и редактируемая часть.
/// Дефолт детерминирован: <c>T{tier}_{slug}{index:00}</c>.
/// Ручное переименование хранит только часть без префикса, поэтому смена яруса
/// не ломает запись. Источник правды о реестре — <c>docs/substances.md</c>.
/// </summary>
public static class SubstanceNames
{
    private const int MaxEditableLength = 40;

    private static volatile ImmutableDictionary<uint, string> _overrides =
        ImmutableDictionary<uint, string>.Empty;

    /// <summary>Английский слаг яруса: precursor / compound / material / conglomerate.</summary>
    public static string TierSlug(int tier) => tier switch
    {
        0 => "precursor",
        1 => "compound",
        2 => "material",
        3 => "conglomerate",
        _ => string.Empty,
    };

    /// <summary>Фиксированный префикс имени <c>T{n}_</c>; у неизвестного LedgerId пусто.</summary>
    public static string NamePrefix(LedgerId id) =>
        TierOf(id) is var tier && tier >= 0 ? $"T{tier}_" : string.Empty;

    /// <summary>Индекс вещества внутри яруса (0-based) в виде двух знаков.</summary>
    public static string DefaultIndex(LedgerId id)
    {
        var tier = TierOf(id);
        if (tier < 0)
            return string.Empty;

        var first = FirstLedgerOf(tier);
        return (id.Value - first).ToString("00");
    }

    /// <summary>Дефолтная редактируемая часть: <c>slugNN</c>.</summary>
    public static string DefaultEditablePart(LedgerId id)
    {
        var tier = TierOf(id);
        return tier < 0 ? string.Empty : TierSlug(tier) + DefaultIndex(id);
    }

    /// <summary>Дефолтное полное имя, если переопределения нет.</summary>
    public static string DefaultName(LedgerId id) =>
        TierOf(id) < 0 ? $"?{id.Value}" : NamePrefix(id) + DefaultEditablePart(id);

    /// <summary>Текущая редактируемая часть имени (без префикса).</summary>
    public static string EditablePart(LedgerId id)
    {
        if (TierOf(id) < 0)
            return GetName(id);

        var prefix = NamePrefix(id);
        var name = GetName(id);
        return name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name;
    }

    /// <summary>Полное имя: переопределение, если есть, иначе дефолт.</summary>
    public static string GetName(LedgerId id) =>
        _overrides.TryGetValue(id.Value, out var editable)
            ? NamePrefix(id) + editable
            : DefaultName(id);

    public static bool IsOverridden(LedgerId id) => _overrides.ContainsKey(id.Value);

    /// <summary>Заменить все переопределения снимком из файла. Некорректные записи пропускаются.</summary>
    public static void ApplyOverrides(IReadOnlyDictionary<uint, string> overrides)
    {
        var next = ImmutableDictionary.CreateBuilder<uint, string>();
        foreach (var (ledgerId, editable) in overrides)
        {
            var id = new LedgerId(ledgerId);
            if (TierOf(id) < 0)
                continue;

            var part = StripKnownPrefix(id, editable);
            if (ValidateEditableName(part).Count > 0)
                continue;

            next[ledgerId] = part;
        }

        _overrides = next.ToImmutable();
    }

    /// <summary>Задать имя без префикса. Значение проверяется тем же правилом, что и API.</summary>
    public static void SetOverride(LedgerId id, string editablePart)
    {
        if (TierOf(id) < 0)
            throw new ArgumentOutOfRangeException(nameof(id), $"Unknown substance ledger {id.Value}");

        var part = StripKnownPrefix(id, editablePart);
        var errors = ValidateEditableName(part);
        if (errors.Count > 0)
            throw new ArgumentException(errors[0], nameof(editablePart));

        _overrides = _overrides.SetItem(id.Value, part);
    }

    public static void ResetOverride(LedgerId id) =>
        _overrides = _overrides.Remove(id.Value);

    public static void ResetAll() => _overrides = ImmutableDictionary<uint, string>.Empty;

    /// <summary>
    /// Проверка редактируемой части: не пусто, не длиннее 40, только латиница,
    /// цифры, дефис и подчёркивание. Пробел, точка, слэш и кириллица запрещены.
    /// </summary>
    public static IReadOnlyList<string> ValidateEditableName(string? editablePart)
    {
        var errors = new List<string>();
        var part = editablePart ?? string.Empty;

        if (part.Length == 0)
            errors.Add("Имя не может быть пустым");
        if (part.Length > MaxEditableLength)
            errors.Add($"Имя длиннее {MaxEditableLength} символов");
        if (part.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            errors.Add("Допустимы только латинские буквы, цифры, дефис и подчёркивание");

        return errors;
    }

    /// <summary>Только имя прекурсора (без префикса, для консоли/вертикальных выводов).</summary>
    public static string PrecursorName(LedgerId id) =>
        TierOf(id) == 0 ? EditablePart(id) : $"P{id.Value}";

    /// <summary>Только базовое имя соединения (без префикса яруса).</summary>
    public static string CompoundName(LedgerId id) => StripTier(GetName(id));

    /// <summary>Ярус вещества: 0..3 по диапазону LedgerId, или -1 для неизвестного.</summary>
    public static int TierOf(LedgerId id) => id.Value switch
    {
        >= 1 and <= 8 => 0,
        >= 101 and <= 112 => 1,
        >= 201 and <= 216 => 2,
        >= 301 and <= 322 => 3,
        _ => -1,
    };

    private static uint FirstLedgerOf(int tier) => tier switch
    {
        0 => 1,
        1 => 101,
        2 => 201,
        _ => 301,
    };

    private static string StripKnownPrefix(LedgerId id, string name)
    {
        var prefix = NamePrefix(id);
        return !string.IsNullOrEmpty(prefix) && name.StartsWith(prefix, StringComparison.Ordinal)
            ? name[prefix.Length..]
            : name;
    }

    private static string StripTier(string name)
    {
        var separator = name.IndexOf('_');
        return separator < 0 ? name : name[(separator + 1)..];
    }
}
