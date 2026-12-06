namespace Izotope.Core.Icons;

/// <summary>
/// Цвета 8 прекурсоров (Ярус 0) и 256 цветов фона (xterm-256 palette).
/// Все цвета — в (R, G, B), 0..255.
/// </summary>
public static class Palette
{
    /// <summary>Данные одного прекурсора: основной цвет, светлый, тёмный.</summary>
    public readonly record struct PrecursorColors(
        byte R, byte G, byte B,
        byte LightR, byte LightG, byte LightB,
        byte DarkR, byte DarkG, byte DarkB);

    public static readonly IReadOnlyDictionary<string, PrecursorColors> Precursors = new Dictionary<string, PrecursorColors>
    {
        ["anchor"]   = new(143, 154, 163, 200, 209, 217,  60,  67,  74),
        ["flow"]     = new( 78, 168, 184, 153, 220, 232,  30,  72,  82),
        ["bond"]     = new(110, 156, 118, 168, 212, 176,  42,  69,  48),
        ["boundary"] = new( 91, 115, 184, 156, 176, 235,  36,  49,  89),
        ["impulse"]  = new(212, 140,  70, 255, 208, 138,  94,  57,  23),
        ["decay"]    = new(184,  74,  74, 235, 141, 141,  82,  29,  29),
        ["signal"]   = new(240, 239, 226, 255, 255, 255, 102,  99,  90),
        ["anomaly"]  = new(163, 100, 196, 221, 168, 250,  70,  36,  89),
    };

    /// <summary>Получить (R, G, B) для ключа прекурсора.</summary>
    public static (byte R, byte G, byte B) GetColor(string key) =>
        Precursors.TryGetValue(key, out var p) ? (p.R, p.G, p.B) : ((byte)128, (byte)128, (byte)128);

    public static (byte R, byte G, byte B) GetLight(string key) =>
        Precursors.TryGetValue(key, out var p) ? (p.LightR, p.LightG, p.LightB) : ((byte)192, (byte)192, (byte)192);

    public static (byte R, byte G, byte B) GetDark(string key) =>
        Precursors.TryGetValue(key, out var p) ? (p.DarkR, p.DarkG, p.DarkB) : ((byte)64, (byte)64, (byte)64);

    /// <summary>
    /// 256-цветная палитра (xterm-256). Хранится как плоский массив R, G, B.
    /// </summary>
    private static readonly byte[] BgPalette = BuildBgPalette();

    private static byte[] BuildBgPalette()
    {
        var pal = new byte[256 * 3];

        // 0-15: стандартные 16 цветов ANSI
        uint[] ansi =
        [
            0x000000, 0x800000, 0x008000, 0x808000,
            0x000080, 0x800080, 0x008080, 0xc0c0c0,
            0x808080, 0xff0000, 0x00ff00, 0xffff00,
            0x0000ff, 0xff00ff, 0x00ffff, 0xffffff,
        ];
        for (var i = 0; i < 16; i++)
        {
            pal[i * 3]     = (byte)((ansi[i] >> 16) & 0xFF);
            pal[i * 3 + 1] = (byte)((ansi[i] >> 8) & 0xFF);
            pal[i * 3 + 2] = (byte)(ansi[i] & 0xFF);
        }

        // 16-231: 6×6×6 куб
        var idx = 16;
        int[] steps = [0, 95, 135, 175, 215, 255];
        for (var r = 0; r < 6; r++)
            for (var g = 0; g < 6; g++)
                for (var b = 0; b < 6; b++)
                {
                    pal[idx * 3]     = (byte)steps[r];
                    pal[idx * 3 + 1] = (byte)steps[g];
                    pal[idx * 3 + 2] = (byte)steps[b];
                    idx++;
                }

        // 232-255: 24 оттенка серого
        for (var i = 0; i < 24; i++)
        {
            var v = (byte)(8 + i * 10);
            pal[(232 + i) * 3]     = v;
            pal[(232 + i) * 3 + 1] = v;
            pal[(232 + i) * 3 + 2] = v;
        }

        return pal;
    }

    public static (byte R, byte G, byte B) GetBg(int index)
    {
        index = Math.Clamp(index, 0, 255);
        var i = index * 3;
        return (BgPalette[i], BgPalette[i + 1], BgPalette[i + 2]);
    }
}