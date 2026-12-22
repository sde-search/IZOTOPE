using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Izotope.Infrastructure.Glyphs;

/// <summary>
/// Стабильный глиф сущности (идентификатор, не координата).
/// Отдельный namespace: внутри ⟨...⟩ стоит маркер ⟐, которого нет в алфавите
/// координатных глифов, поэтому старые TryDecode/EncodeStable работают как раньше.
/// </summary>
public sealed partial class GlyphCodec
{
    private static readonly byte[] EntityMagic = [0x45, 0x4E, 0x54, 0x49, 0x54, 0x59, 0x00, 0x01];
    private const char EntityMarker = '⟐';
    private const string EntityPrefix = "⟨⟐";

    /// <summary>Детерминированный глиф сущности от EntityId (не зависит от координат).</summary>
    public string EncodeEntity(long entityId)
    {
        if (entityId <= 0)
            throw new ArgumentOutOfRangeException(nameof(entityId), "EntityId должен быть положительным.");

        Span<byte> plain = stackalloc byte[PlainSize];
        BinaryPrimitives.WriteInt64LittleEndian(plain, entityId);
        EntityMagic.CopyTo(plain[8..]);

        var mac = HMACSHA256.HashData(_key, plain);
        var nonce = mac[..NonceSize];
        var cipher = new byte[PlainSize];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(_key, TagSize))
            aes.Encrypt(nonce, plain, cipher, tag);

        var packed = new byte[NonceSize + PlainSize + TagSize];
        nonce.CopyTo(packed, 0);
        cipher.CopyTo(packed, NonceSize);
        tag.CopyTo(packed, NonceSize + PlainSize);
        return ToEntityGlyph(packed);
    }

    /// <summary>Декодирует глиф сущности; координатные глифы возвращают false.</summary>
    public bool TryDecodeEntity(string glyph, out long entityId)
    {
        entityId = 0;
        if (string.IsNullOrWhiteSpace(glyph) || !TryUnpackEntity(glyph, out var packed))
            return false;
        if (packed.Length != NonceSize + PlainSize + TagSize)
            return false;

        try
        {
            var plain = new byte[PlainSize];
            using (var aes = new AesGcm(_key, TagSize))
            {
                aes.Decrypt(
                    packed.AsSpan(0, NonceSize),
                    packed.AsSpan(NonceSize, PlainSize),
                    packed.AsSpan(NonceSize + PlainSize, TagSize),
                    plain);
            }

            if (!plain.AsSpan(8).SequenceEqual(EntityMagic))
                return false;
            entityId = BinaryPrimitives.ReadInt64LittleEndian(plain);
            return entityId > 0;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static string ToEntityGlyph(byte[] data)
    {
        var raw = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                raw.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }

        if (bits > 0)
            raw.Append(Alphabet[(buffer << (5 - bits)) & 31]);

        var grouped = new StringBuilder();
        grouped.Append(EntityPrefix);
        for (var i = 0; i < raw.Length; i++)
        {
            if (i > 0 && i % 4 == 0)
                grouped.Append(' ');
            grouped.Append(raw[i]);
        }

        grouped.Append('⟩');
        return grouped.ToString();
    }

    private static bool TryUnpackEntity(string glyph, out byte[] packed)
    {
        packed = [];
        var span = glyph.AsSpan().Trim();
        var open = span.IndexOf('⟨');
        var close = open >= 0 ? span[(open + 1)..].IndexOf('⟩') : -1;
        if (open < 0 || close < 0)
            return false;
        var core = span.Slice(open + 1, close).ToString();
        var markerIndex = core.IndexOf(EntityMarker);
        if (markerIndex < 0)
            return false;
        // Маркер должен идти сразу после открывающей скобки (допускаем пробелы).
        if (!string.IsNullOrWhiteSpace(core[..markerIndex]))
            return false;

        var body = core[(markerIndex + 1)..];
        var cleaned = new StringBuilder(body.Length);
        for (var i = 0; i < body.Length; i++)
        {
            var c = body[i];
            if (char.IsWhiteSpace(c))
                continue;
            if (c == ':' && i + 1 < body.Length && body[i + 1] == ':')
            {
                i++;
                continue;
            }
            cleaned.Append(c);
        }

        if (cleaned.Length == 0)
            return false;

        var bytes = new List<byte>(44);
        var buffer = 0;
        var bits = 0;
        foreach (var c in cleaned.ToString())
        {
            var value = Alphabet.IndexOf(c);
            if (value < 0)
                return false;
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits < 8)
                continue;
            bits -= 8;
            bytes.Add((byte)((buffer >> bits) & 0xFF));
        }

        if (bytes.Count < 44)
            return false;
        packed = bytes.Take(44).ToArray();
        return true;
    }
}
