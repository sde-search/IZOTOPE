using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// Квантованное значение энергии в целых квантах (UInt128).
/// Все расчеты энергии ведутся строго в целых числах — никаких float/double/decimal.
/// </summary>
[JsonConverter(typeof(QuantumEnergyJsonConverter))]
public readonly record struct QuantumEnergy(UInt128 Value)
{
    public static readonly QuantumEnergy Zero = new(UInt128.Zero);

    public static QuantumEnergy operator +(QuantumEnergy a, QuantumEnergy b)
    {
        checked
        {
            return new QuantumEnergy(a.Value + b.Value);
        }
    }

    public static QuantumEnergy operator -(QuantumEnergy a, QuantumEnergy b)
    {
        if (b.Value > a.Value)
            throw new OverflowException("QuantumEnergy subtraction would result in negative value");

        checked
        {
            return new QuantumEnergy(a.Value - b.Value);
        }
    }

    public static bool operator <(QuantumEnergy a, QuantumEnergy b) => a.Value < b.Value;
    public static bool operator >(QuantumEnergy a, QuantumEnergy b) => a.Value > b.Value;
    public static bool operator <=(QuantumEnergy a, QuantumEnergy b) => a.Value <= b.Value;
    public static bool operator >=(QuantumEnergy a, QuantumEnergy b) => a.Value >= b.Value;

    public override string ToString() => Value.ToString();

    public static QuantumEnergy Parse(string s) => new(UInt128.Parse(s));

    public static bool TryParse(string? s, out QuantumEnergy result)
    {
        if (UInt128.TryParse(s, out var val))
        {
            result = new QuantumEnergy(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class QuantumEnergyJsonConverter : JsonConverter<QuantumEnergy>
{
    public override QuantumEnergy Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string token for QuantumEnergy");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("QuantumEnergy string is null or empty");

        return QuantumEnergy.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, QuantumEnergy value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}