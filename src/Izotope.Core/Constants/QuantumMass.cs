using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// Квантованное значение массы в целых квантах (UInt128).
/// Все расчеты массы ведутся строго в целых числах — никаких float/double/decimal.
/// </summary>
[JsonConverter(typeof(QuantumMassJsonConverter))]
public readonly record struct QuantumMass(UInt128 Value)
{
    public static readonly QuantumMass Zero = new(UInt128.Zero);

    public static QuantumMass operator +(QuantumMass a, QuantumMass b)
    {
        checked
        {
            return new QuantumMass(a.Value + b.Value);
        }
    }

    public static QuantumMass operator -(QuantumMass a, QuantumMass b)
    {
        if (b.Value > a.Value)
            throw new OverflowException("QuantumMass subtraction would result in negative value");

        checked
        {
            return new QuantumMass(a.Value - b.Value);
        }
    }

    public static bool operator <(QuantumMass a, QuantumMass b) => a.Value < b.Value;
    public static bool operator >(QuantumMass a, QuantumMass b) => a.Value > b.Value;
    public static bool operator <=(QuantumMass a, QuantumMass b) => a.Value <= b.Value;
    public static bool operator >=(QuantumMass a, QuantumMass b) => a.Value >= b.Value;

    public override string ToString() => Value.ToString();

    public static QuantumMass Parse(string s) => new(UInt128.Parse(s));

    public static bool TryParse(string? s, out QuantumMass result)
    {
        if (UInt128.TryParse(s, out var val))
        {
            result = new QuantumMass(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class QuantumMassJsonConverter : JsonConverter<QuantumMass>
{
    public override QuantumMass Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string token for QuantumMass");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("QuantumMass string is null or empty");

        return QuantumMass.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, QuantumMass value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}