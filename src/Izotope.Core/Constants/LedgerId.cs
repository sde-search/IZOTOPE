using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// ID леджера вещества в TigerBeetle (uint).
/// Каждое зарегистрированное вещество получает уникальный LedgerId.
/// </summary>
[JsonConverter(typeof(LedgerIdJsonConverter))]
public readonly record struct LedgerId(uint Value)
{
    public static readonly LedgerId Zero = new(0);

    public override string ToString() => Value.ToString();

    public static LedgerId Parse(string s) => new(uint.Parse(s));

    public static bool TryParse(string? s, out LedgerId result)
    {
        if (uint.TryParse(s, out var val))
        {
            result = new LedgerId(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class LedgerIdJsonConverter : JsonConverter<LedgerId>
{
    // Пишем всегда строкой. Читаем и строку, и число: файлы, собранные руками,
    // часто содержат `101` вместо `"101"`, и падать на этом из-за старта сервера нельзя.
    public override LedgerId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.TryGetUInt32(out var number))
                throw new JsonException("LedgerId number is out of range");
            return new LedgerId(number);
        }

        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string or number token for LedgerId");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("LedgerId string is null or empty");

        return LedgerId.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, LedgerId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}