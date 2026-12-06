namespace Izotope.Core.Icons;

/// <summary>
/// Буфер 32×32 RGBA (4096 байт) для пиксельных иконок.
/// Каждый пиксель — 4 байта: R, G, B, A.
/// </summary>
public sealed class IconRgba
{
    public const int Size = 32;
    public const int DataLength = Size * Size * 4; // 4096

    private readonly byte[] _data;

    public IconRgba()
    {
        _data = new byte[DataLength];
    }

    public byte[] Data => _data;

    public void SetPixel(int x, int y, byte r, byte g, byte b, byte a = 255)
    {
        if (x < 0 || x >= Size || y < 0 || y >= Size) return;
        var i = (y * Size + x) * 4;
        _data[i] = r;
        _data[i + 1] = g;
        _data[i + 2] = b;
        _data[i + 3] = a;
    }

    public void SetPixel(int x, int y, (byte R, byte G, byte B) color, byte a = 255) =>
        SetPixel(x, y, color.R, color.G, color.B, a);

    public void SetPixel(int x, int y, (byte R, byte G, byte B) color, int alpha) =>
        SetPixel(x, y, color.R, color.G, color.B, (byte)alpha);

    /// <summary>Залить весь фон одним цветом.</summary>
    public void Fill(byte r, byte g, byte b, byte a = 255)
    {
        for (var i = 0; i < _data.Length; i += 4)
        {
            _data[i] = r;
            _data[i + 1] = g;
            _data[i + 2] = b;
            _data[i + 3] = a;
        }
    }

    /// <summary>Залить весь фон цветом из Palette.</summary>
    public void FillBg(int bgIndex)
    {
        var (r, g, b) = Palette.GetBg(bgIndex);
        Fill(r, g, b);
    }

    /// <summary>Горизонтальная линия.</summary>
    public void HLine(int x1, int x2, int y, byte r, byte g, byte b, byte a = 255)
    {
        for (var x = x1; x <= x2; x++)
            SetPixel(x, y, r, g, b, a);
    }

    /// <summary>Вертикальная линия.</summary>
    public void VLine(int x, int y1, int y2, byte r, byte g, byte b, byte a = 255)
    {
        for (var y = y1; y <= y2; y++)
            SetPixel(x, y, r, g, b, a);
    }

    /// <summary>Проверка идентичности двух иконок (побайтово).</summary>
    public bool Equals(IconRgba other)
    {
        if (other is null) return false;
        return _data.AsSpan().SequenceEqual(other._data.AsSpan());
    }
}