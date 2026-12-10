using System.Globalization;
using System.Text.Json;

namespace Izotope.Core.Mechanics;

/// <summary>Строковый параметр свойства: обычное число или JSON RandomSpec.</summary>
public static class RandomParameter
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static bool TryParse(string? value, out RandomSpec spec)
    {
        spec = null!;
        var text = (value ?? "").Trim();
        if (text.Length == 0 || text[0] != '{')
            return false;
        try
        {
            var parsed = JsonSerializer.Deserialize<RandomSpec>(text, Json);
            if (parsed == null || RandomRules.Validate(parsed).Count > 0)
                return false;
            spec = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static long ResolveNumber(
        string? value,
        IRandomizer randomizer,
        ulong seed,
        long fallback = 0)
    {
        var text = (value ?? "").Trim();
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            return number;
        if (TryParse(text, out var spec))
            return (long)randomizer.Roll(spec, new UInt128(0, seed));
        return fallback;
    }
}
