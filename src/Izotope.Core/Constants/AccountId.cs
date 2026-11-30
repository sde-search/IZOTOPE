using System.Text.Json;
using System.Text.Json.Serialization;

namespace Izotope.Core.Constants;

/// <summary>
/// 128-битный адрес счета в TigerBeetle.
/// Вычисляется из EntityId (ulong) и LedgerId (uint) по формуле:
/// AccountId = (UInt128)entityId &lt;&lt; 32 | ledgerId
/// </summary>
[JsonConverter(typeof(AccountIdJsonConverter))]
public readonly record struct AccountId(UInt128 Value)
{
    public static readonly AccountId Zero = new(UInt128.Zero);

    /// <summary>
    /// Создает AccountId из EntityId и LedgerId по детерминированной схеме.
    /// EntityId (64 бита) помещается в старшие разряды, LedgerId (32 бита) — в младшие.
    /// </summary>
    public static AccountId From(EntityId entityId, LedgerId ledgerId)
    {
        return new AccountId((UInt128)entityId.Value << 32 | ledgerId.Value);
    }

    /// <summary>
    /// Извлекает EntityId из старших 64 бит AccountId.
    /// </summary>
    public EntityId GetEntityId() => new((ulong)(Value >> 32));

    /// <summary>
    /// Извлекает LedgerId из младших 32 бит AccountId.
    /// </summary>
    public LedgerId GetLedgerId() => new((uint)(Value & 0xFFFFFFFF));

    /// <summary>
    /// Разбирает AccountId обратно на EntityId и LedgerId.
    /// </summary>
    public void Deconstruct(out EntityId entityId, out LedgerId ledgerId)
    {
        entityId = GetEntityId();
        ledgerId = GetLedgerId();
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