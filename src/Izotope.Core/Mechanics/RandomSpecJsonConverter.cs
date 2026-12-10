using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Читает и пишет RandomSpec. Values принимает и строки/числа (choice),
/// и объекты {value, weight} (weighted).
/// </summary>
public sealed class RandomSpecJsonConverter : JsonConverter<RandomSpec>
{
    public override RandomSpec Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var rule = root.TryGetProperty("rule", out var ruleElement) && ruleElement.ValueKind == JsonValueKind.String
            ? ruleElement.GetString() ?? "range"
            : "range";
        var values = new List<RandomValue>();
        if (root.TryGetProperty("values", out var valuesElement) && valuesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in valuesElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    values.Add(new RandomValue
                    {
                        Value = ReadMass(item, "value"),
                        Weight = item.TryGetProperty("weight", out _) ? ReadMass(item, "weight") : UInt128.One,
                    });
                }
                else
                {
                    values.Add(new RandomValue { Value = ReadPrimitive(item), Weight = UInt128.One });
                }
            }
        }

        return new RandomSpec
        {
            Rule = rule,
            Min = ReadMass(root, "min"),
            Max = ReadMass(root, "max"),
            Step = root.TryGetProperty("step", out _) ? ReadMass(root, "step") : UInt128.One,
            Values = values,
        };
    }

    public override void Write(Utf8JsonWriter writer, RandomSpec value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("rule", value.Rule);
        writer.WriteString("min", value.Min.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("max", value.Max.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("step", value.Step.ToString(CultureInfo.InvariantCulture));
        writer.WritePropertyName("values");
        writer.WriteStartArray();
        foreach (var item in value.Values)
        {
            writer.WriteStartObject();
            writer.WriteString("value", item.Value.ToString(CultureInfo.InvariantCulture));
            writer.WriteString("weight", item.Weight.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static UInt128 ReadMass(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
            return UInt128.Zero;
        return ReadPrimitive(value);
    }

    private static UInt128 ReadPrimitive(JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        return UInt128.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : UInt128.Zero;
    }
}
