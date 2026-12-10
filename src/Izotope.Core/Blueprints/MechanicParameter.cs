using System.Globalization;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Описание параметра механики: имя, подпись, тип, значение по умолчанию.
/// Значения хранятся строками; Number разбирается целочисленно, Select — из <see cref="Options"/>.
/// </summary>
public sealed class MechanicParameter
{
    public required string Name { get; init; }
    public required string Title { get; init; }
    public MechanicParameterKind Kind { get; init; } = MechanicParameterKind.Number;
    public string DefaultValue { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>Допустимые значения для <see cref="MechanicParameterKind.Select"/>.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Человеческие подписи для Options; пусто — показывать Options.</summary>
    public IReadOnlyList<string> OptionLabels { get; init; } = [];

    /// <summary>Единица измерения для Number (например, «квант», «ед./ч»).</summary>
    public string Unit { get; init; } = "";

    /// <summary>Берёт значение из словаря или дефолт; Number возвращает null, если это не целое.</summary>
    public long? ParseNumber(IReadOnlyDictionary<string, string>? values)
    {
        if (Kind != MechanicParameterKind.Number)
            return null;

        var raw = values != null && values.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : DefaultValue;

        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    /// <summary>Значение выбора из списка или дефолт; пустая строка, если валидного нет.</summary>
    public string ParseSelect(IReadOnlyDictionary<string, string>? values)
    {
        if (Kind != MechanicParameterKind.Select)
            return "";

        var raw = values != null && values.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : DefaultValue;

        return Options.Contains(raw, StringComparer.Ordinal) ? raw : "";
    }
}
