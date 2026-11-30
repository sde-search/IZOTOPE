using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// 128-битный адрес счета в TigerBeetle.
/// Вычисляется из EntityId и LedgerId по формуле:
/// AccountId = (UInt128)entityId &lt;&lt; 32 | ledgerId
/// </summary>
[JsonConverter(typeof(AccountIdJsonConverter))]
public readonly record struct AccountId(UInt128 Value)
{
    public static readonly AccountId Zero = new(UInt128.Zero);

    /// <summary>
    /// Создает AccountId из EntityId и LedgerId по детерминированной схеме.
    /// </summary>
    public static AccountId From(EntityId entityId, LedgerId ledgerId)
    {
        return new AccountId((UInt128)entityId.Value << 32 | ledgerId.Value);
    }

    /// <summary>
    /// Разбирает AccountId обратно на EntityId (старшие 96 бит) и LedgerId (младшие 32 бита).
    /// </summary>
    public void Deconstruct(out EntityId entityId, out LedgerId ledgerId)
    {
        entityId = new EntityId(Value >> 32);
        ledgerId = new LedgerId((uint)(Value & 0xFFFFFFFF));
    }

    public override string ToString() => Value.ToString();

    public static AccountId Parse(string s) => new(UInt128.Parse(s));

    public static bool TryParse(string? s, out AccountId result)
    {
        if (UInt128.TryParse(s, out var val))
        {
            result = new AccountId(val);
            return true;
        }
        result = Zero;
        return false;
    }
}

public sealed class AccountIdJsonConverter : JsonConverter<AccountId>
{
    public override AccountId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Expected string token for AccountId");

        var s = reader.GetString();
        if (string.IsNullOrEmpty(s))
            throw new JsonException("AccountId string is null or empty");

        return AccountId.Parse(s);
    }

    public override void Write(Utf8JsonWriter writer, AccountId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value.ToString());
    }
}