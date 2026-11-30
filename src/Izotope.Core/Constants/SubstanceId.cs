using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// ID зарегистрированного составного вещества в реестре substances.
/// </summary>
[JsonConverter(typeof(SubstanceIdJsonConverter))]
public readonly record struct SubstanceId(UInt128 Value)
{
    public static readonly SubstanceId Zero = new(UInt128.Zero);

    public override string ToString() => Value.ToString();

    public static SubstanceId Parse(string s) => new(UInt128.Parse(s));

    public static bool TryParse(string? s, out SubstanceId result)
    {
        if (UInt128.TryParse(s, out var val))
        {
            result = new SubstanceId(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class SubstanceIdJsonConverter : JsonConverter<SubstanceId>
{
    public override SubstanceId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string token for SubstanceId");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("SubstanceId string is null or empty");

        return SubstanceId.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, SubstanceId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}