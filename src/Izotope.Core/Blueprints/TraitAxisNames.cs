using System.Collections.Immutable;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Подписи восьми осей вещества. Ключ оси стабилен, поэтому переименование
/// в интерфейсе не ломает код и JSON. В файле хранятся только переопределения;
/// нет записи — подпись <c>axisNN</c>.
/// </summary>
public static class TraitAxisNames
{
    private const int MaxLength = 40;

    private static volatile ImmutableDictionary<string, string> _overrides =
        ImmutableDictionary<string, string>.Empty;

    /// <summary>Текущая подпись: переопределение, если есть, иначе дефолт <c>axisNN</c>.</summary>
    public static string GetTitle(string key) =>
        _overrides.TryGetValue(key, out var title) ? title : TraitAxes.DefaultTitle(key);

    public static bool IsOverridden(string key) => _overrides.ContainsKey(key);

    /// <summary>Заменить все переопределения снимком из файла. Некорректные записи пропускаются.</summary>
    public static void ApplyOverrides(IReadOnlyDictionary<string, string> overrides)
    {
        var next = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var (key, title) in overrides)
        {
            if (!TraitAxes.IsKnown(key))
                continue;

            var value = (title ?? string.Empty).Trim();
            if (ValidateTitle(value).Count > 0)
                continue;

            next[key] = value;
        }

        _overrides = next.ToImmutable();
    }

    /// <summary>Задать подпись оси. Значение проверяется тем же правилом, что и API.</summary>
    public static void SetOverride(string key, string title)
    {
        if (!TraitAxes.IsKnown(key))
            throw new ArgumentOutOfRangeException(nameof(key), key, "Неизвестная ось вещества");

        var value = (title ?? string.Empty).Trim();
        var errors = ValidateTitle(value);
        if (errors.Count > 0)
            throw new ArgumentException(errors[0], nameof(title));

        _overrides = _overrides.SetItem(key, value);
    }

    public static void ResetOverride(string key) => _overrides = _overrides.Remove(key);

    public static void ResetAll() => _overrides = ImmutableDictionary<string, string>.Empty;

    /// <summary>
    /// Проверка подписи: не пусто, не длиннее 40, только буквы, цифры, пробел,
    /// точка, дефис и подчёркивание. Кириллица разрешена — это подпись, не ключ.
    /// </summary>
    public static IReadOnlyList<string> ValidateTitle(string? title)
    {
        var errors = new List<string>();
        var value = (title ?? string.Empty).Trim();

        if (value.Length == 0)
            errors.Add("Имя не может быть пустым");
        if (value.Length > MaxLength)
            errors.Add($"Имя длиннее {MaxLength} символов");
        if (value.Any(c => !char.IsLetterOrDigit(c) && c != ' ' && c != '.' && c != '-' && c != '_'))
            errors.Add("Допустимы буквы, цифры, пробел, точка, дефис и подчёркивание");

        return errors;
    }
}
