using System.Globalization;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Описание параметра механики: имя, подпись, тип, значение по умолчанию.
/// Значения хранятся строками; Number разбирается целочисленно.
/// </summary>
public sealed class MechanicParameter
{
    public required string Name { get; init; }
    public required string Title { get; init; }
    public MechanicParameterKind Kind { get; init; } = MechanicParameterKind.Number;
    public string DefaultValue { get; init; } = "";
    public string Description { get; init; } = "";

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
}
