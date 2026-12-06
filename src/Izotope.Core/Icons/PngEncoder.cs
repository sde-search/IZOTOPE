using System.IO.Compression;

namespace Izotope.Core.Icons;

/// <summary>
/// Минимальный PNG-энкодер для 32×32 RGBA изображений.
/// Без внешних зависимостей — использует встроенный DeflateStream.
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
            w.WriteBigEndian(32); // width
            w.WriteBigEndian(32); // height
            w.Write((byte)8);     // bit depth
            w.Write((byte)6);     // color type RGBA
            w.Write((byte)0);     // compression
            w.Write((byte)0);     // filter
            w.Write((byte)0);     // interlace
        });

        // IDAT: deflated pixel data
        var rawPixelData = BuildRawPixels(icon.Data);
        var deflated = DeflateRaw(rawPixelData);
        WriteChunk(bw, "IDAT", w => w.Write(deflated));

        // IEND
        WriteChunk(bw, "IEND", null);

        return ms.ToArray();
    }

    private static byte[] BuildRawPixels(byte[] rgba)
    {
        // Каждая строка: filter_byte(0) + 32*4 RGBA
        var rowLen = 1 + 32 * 4;
        var raw = new byte[32 * rowLen];
        for (var y = 0; y < 32; y++)
        {
            var offset = y * rowLen;
            raw[offset] = 0; // filter: None
            Buffer.BlockCopy(rgba, y * 32 * 4, raw, offset + 1, 32 * 4);
        }
        return raw;
    }

    private static byte[] DeflateRaw(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
            deflate.Write(data, 0, data.Length);
        return output.ToArray();
    }

    private static void WriteChunk(BinaryWriter bw, string type, Action<BinaryWriter>? writeData)
    {
        // 1. Собираем данные чанка во временный буфер для CRC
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

        // 2. Длина данных (big-endian)
        bw.WriteBigEndian(chunkData.Length);

        // 3. Тип чанка (ASCII)
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        bw.Write(typeBytes);

        // 4. Данные
        if (chunkData.Length > 0)
            bw.Write(chunkData);

        // 5. CRC32 (type + data)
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