using System.IO.Compression;

namespace Izotope.Core.Icons;

/// <summary>
/// Минимальный PNG-энкодер для 32×32 RGBA изображений.
/// Использует ZLibStream (RFC 1950) — то, что требует спецификация PNG.
/// </summary>
public static class PngEncoder
{
    /// <summary>Кодирует IconRgba (32×32 RGBA) в PNG (byte[]).</summary>
    public static byte[] Encode(IconRgba icon)
    {
        ArgumentNullException.ThrowIfNull(icon);

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true);

        // PNG signature
        bw.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

        // IHDR
        WriteChunk(bw, "IHDR", w =>
        {
            w.WriteBigEndian(32);
            w.WriteBigEndian(32);
            w.Write((byte)8);
            w.Write((byte)6); // RGBA
            w.Write((byte)0); // compression
            w.Write((byte)0); // filter
            w.Write((byte)0); // interlace
        });

        // IDAT: pixel data, zlib-compressed
        var rawPixelData = BuildRawPixels(icon.Data);
        var zlibData = CompressZlib(rawPixelData);
        WriteChunk(bw, "IDAT", w => w.Write(zlibData));

        // IEND
        WriteChunk(bw, "IEND", null);

        return ms.ToArray();
    }

    private static byte[] BuildRawPixels(byte[] rgba)
    {
        var rowLen = 1 + 32 * 4;
        var raw = new byte[32 * rowLen];
        for (var y = 0; y < 32; y++)
        {
            raw[y * rowLen] = 0; // filter: None
            Buffer.BlockCopy(rgba, y * 32 * 4, raw, y * rowLen + 1, 32 * 4);
        }
        return raw;
    }

    /// <summary>
    /// Сжимает данные в формат Zlib (RFC 1950):
    ///   2 байта заголовка (CMF + FLG)
    ///   Deflate-данные (RFC 1951)
    ///   4 байта Adler-32
    /// </summary>
    private static byte[] CompressZlib(byte[] data)
    {
        // 1. Deflate
        byte[] deflated;
        using (var deflateStream = new MemoryStream())
        {
            using (var ds = new DeflateStream(deflateStream, CompressionLevel.Fastest, leaveOpen: true))
                ds.Write(data, 0, data.Length);
            deflated = deflateStream.ToArray();
        }

        // 2. Adler-32
        var adler = Adler32(data);

        // 3. Собираем Zlib: 2 байта заголовка + deflated + 4 байта Adler
        // CMF = 0x78 (deflate, window=32K), FLG = 0x01 (no dict, check bits)
        var result = new byte[2 + deflated.Length + 4];
        result[0] = 0x78;
        result[1] = 0x01;
        Buffer.BlockCopy(deflated, 0, result, 2, deflated.Length);
        result[^4] = (byte)((adler >> 24) & 0xFF);
        result[^3] = (byte)((adler >> 16) & 0xFF);
        result[^2] = (byte)((adler >> 8) & 0xFF);
        result[^1] = (byte)(adler & 0xFF);

        return result;
    }

    private static uint Adler32(byte[] data)
    {
        const uint mod = 65521;
        uint a = 1, b = 0;
        foreach (var by in data)
        {
            a = (a + by) % mod;
            b = (b + a) % mod;
        }
        return (b << 16) | a;
    }

    private static void WriteChunk(BinaryWriter bw, string type, Action<BinaryWriter>? writeData)
    {
        byte[] chunkData;
        if (writeData != null)
        {
            using var dataMs = new MemoryStream();
            using var dataBw = new BinaryWriter(dataMs, System.Text.Encoding.UTF8, leaveOpen: true);
            writeData(dataBw);
            dataBw.Flush();
            chunkData = dataMs.ToArray();
        }
        else
        {
            chunkData = [];
        }

        bw.WriteBigEndian(chunkData.Length);

        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        bw.Write(typeBytes);

        if (chunkData.Length > 0)
            bw.Write(chunkData);

        var crcInput = new byte[typeBytes.Length + chunkData.Length];
        Buffer.BlockCopy(typeBytes, 0, crcInput, 0, typeBytes.Length);
        if (chunkData.Length > 0)
            Buffer.BlockCopy(chunkData, 0, crcInput, typeBytes.Length, chunkData.Length);
        var crc = Crc32(crcInput);
        bw.WriteBigEndian((int)crc);
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320);
        }
        return crc ^ 0xFFFFFFFF;
    }

    private static void WriteBigEndian(this BinaryWriter w, int value)
    {
        var bytes = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(value));
        w.Write(bytes);
    }

    private static void WriteBigEndian(this BinaryWriter w, uint value)
    {
        var bytes = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder((int)value));
        w.Write(bytes);
    }
}