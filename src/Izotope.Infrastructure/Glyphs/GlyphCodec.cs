using System.Security.Cryptography;
using System.Text;

namespace Izotope.Infrastructure.Glyphs;

/// <summary>
/// Шифрует координаты в глиф. Ключ остаётся на сервере, клиент формулы не видит.
/// </summary>
public sealed partial class GlyphCodec
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int PlainSize = 16;
    private const string Alphabet = "⌬⟁✶✸⬡⬢✧✦◈◇◆※ЖΨΩΛΞΠΣΦ0123456789АБ";

    private readonly byte[] _key;

    public GlyphCodec(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        _key = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
    }

    /// <summary>
    /// Кодирует координаты в нестабильный глиф (случайный nonce).
    /// </summary>
    public string Encode(long x, long y) => EncodeInternal(x, y, deterministic: false);

    /// <summary>
    /// Кодирует координаты в стабильный (неизменный) глиф для исследованных секторов.
    /// Одна и та же точка (x, y) всегда даёт одинаковую строку глифа, которую можно передать другому игроку.
    /// </summary>
    public string EncodeStable(long x, long y) => EncodeInternal(x, y, deterministic: true);

    private string EncodeInternal(long x, long y, bool deterministic)
    {
        Span<byte> plain = stackalloc byte[PlainSize];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(plain, x);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(plain[8..], y);

        byte[] nonce;
        if (deterministic)
        {
            var mac = HMACSHA256.HashData(_key, plain);
            nonce = mac[..NonceSize];
        }
        else
        {
            nonce = RandomNumberGenerator.GetBytes(NonceSize);
        }

        var cipher = new byte[PlainSize];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag);

        var packed = new byte[NonceSize + PlainSize + TagSize];
        nonce.CopyTo(packed, 0);
        cipher.CopyTo(packed, NonceSize);
        tag.CopyTo(packed, NonceSize + PlainSize);
        return ToGlyph(packed);
    }

    public bool TryDecode(string glyph, out long x, out long y)
    {
        x = 0;
        y = 0;
        if (string.IsNullOrWhiteSpace(glyph) || !TryUnpack(glyph, out var packed))
            return false;
        if (packed.Length != NonceSize + PlainSize + TagSize)
            return false;

        try
        {
            var plain = new byte[PlainSize];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(
                packed.AsSpan(0, NonceSize),
                packed.AsSpan(NonceSize, PlainSize),
                packed.AsSpan(NonceSize + PlainSize, TagSize),
                plain);
            if (plain.AsSpan(8).SequenceEqual(EntityMagic))
                return false;
            x = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(plain);
            y = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(plain.AsSpan(8));
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static string ToGlyph(byte[] data)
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
        grouped.Append('⟨');
        for (var i = 0; i < raw.Length; i++)
        {
            if (i > 0 && i % 4 == 0)
                grouped.Append(' ');
            grouped.Append(raw[i]);
        }

        grouped.Append('⟩');
        return grouped.ToString();
    }

    private static bool TryUnpack(string glyph, out byte[] packed)
    {
        packed = [];
        var span = glyph.AsSpan();
        var open = span.IndexOf('⟨');
        var close = open >= 0 ? span[(open + 1)..].IndexOf('⟩') : -1;
        var core = close >= 0
            ? span.Slice(open + 1, close).ToString()
            : glyph;

        var cleaned = new StringBuilder(core.Length);
        for (var i = 0; i < core.Length; i++)
        {
            var c = core[i];
            if (char.IsWhiteSpace(c) || c == '⟨' || c == '⟩')
                continue;
            if (c == ':' && i + 1 < core.Length && core[i + 1] == ':')
            {
                i++;
                continue;
            }
            cleaned.Append(c);
        }

        var raw = cleaned.ToString();
        if (raw.Length == 0)
            return false;

        var bytes = new List<byte>(44);
        var buffer = 0;
        var bits = 0;
        foreach (var c in raw)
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
