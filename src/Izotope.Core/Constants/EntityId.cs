using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// 64-битный ID любой игровой сущности (корабль, станция, планета, игрок).
/// Отображается на BIGINT в PostgreSQL.
/// </summary>
[JsonConverter(typeof(EntityIdJsonConverter))]
public readonly record struct EntityId(ulong Value)
{
    public static readonly EntityId Zero = new(0);

    public override string ToString() => Value.ToString();

    public static EntityId Parse(string s) => new(ulong.Parse(s));

    public static bool TryParse(string? s, out EntityId result)
    {
        if (ulong.TryParse(s, out var val))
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