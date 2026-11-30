using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// 128-битный ID любой игровой сущности (корабль, станция, планета, игрок).
/// </summary>
[JsonConverter(typeof(EntityIdJsonConverter))]
public readonly record struct EntityId(UInt128 Value)
{
    public static readonly EntityId Zero = new(UInt128.Zero);

    public override string ToString() => Value.ToString();

    public static EntityId Parse(string s) => new(UInt128.Parse(s));

    public static bool TryParse(string? s, out EntityId result)
    {
        if (UInt128.TryParse(s, out var val))
        {
            result = new EntityId(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class EntityIdJsonConverter : JsonConverter<EntityId>
{
    public override EntityId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string token for EntityId");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("EntityId string is null or empty");

        return EntityId.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, EntityId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}