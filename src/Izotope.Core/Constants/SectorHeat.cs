using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// Тепло сектора (энтропийный счетчик) в целых квантах (UInt128).
/// Растет при любых активных действиях (движение, синтез, сканирование)
/// и естественным образом рассеивается в пустоту.
/// </summary>
[JsonConverter(typeof(SectorHeatJsonConverter))]
public readonly record struct SectorHeat(UInt128 Value)
{
    public static readonly SectorHeat Zero = new(UInt128.Zero);

    public static SectorHeat operator +(SectorHeat a, SectorHeat b)
    {
        checked
        {
            return new SectorHeat(a.Value + b.Value);
        }
    }

    public static SectorHeat operator -(SectorHeat a, SectorHeat b)
    {
        if (b.Value > a.Value)
            throw new OverflowException("SectorHeat subtraction would result in negative value");

        checked
        {
            return new SectorHeat(a.Value - b.Value);
        }
    }

    public static bool operator <(SectorHeat a, SectorHeat b) => a.Value < b.Value;
    public static bool operator >(SectorHeat a, SectorHeat b) => a.Value > b.Value;
    public static bool operator <=(SectorHeat a, SectorHeat b) => a.Value <= b.Value;
    public static bool operator >=(SectorHeat a, SectorHeat b) => a.Value >= b.Value;

    public override string ToString() => Value.ToString();

    public static SectorHeat Parse(string s) => new(UInt128.Parse(s));

    public static bool TryParse(string? s, out SectorHeat result)
    {
        if (UInt128.TryParse(s, out var val))
        {
            result = new SectorHeat(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class SectorHeatJsonConverter : JsonConverter<SectorHeat>
{
    public override SectorHeat Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string token for SectorHeat");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("SectorHeat string is null or empty");

        return SectorHeat.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, SectorHeat value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}