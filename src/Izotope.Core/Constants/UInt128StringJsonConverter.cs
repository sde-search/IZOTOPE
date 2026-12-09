using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// UInt128 в JSON строго строкой (защита от потери точности в браузере).
/// Читает и строку, и число — старые файлы без кавычек остаются совместимыми.
/// </summary>
public sealed class UInt128StringJsonConverter : JsonConverter<UInt128>
{
    public override UInt128 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                var text = reader.GetString();
                if (string.IsNullOrWhiteSpace(text)
                    || !UInt128.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                {
                    throw new JsonException($"UInt128: ожидалась строка цифр, получено '{text}'.");
                }

                return parsed;

            case JsonTokenType.Number:
                using (var document = JsonDocument.ParseValue(ref reader))
                {
                    var raw = document.RootElement.GetRawText();
                    if (!UInt128.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                        throw new JsonException($"UInt128: число '{raw}' вне диапазона.");
                    return number;
                }

            default:
                throw new JsonException($"UInt128: неподдерживаемый токен {reader.TokenType}.");
        }
    }

    public override void Write(Utf8JsonWriter writer, UInt128 value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
    }
}
