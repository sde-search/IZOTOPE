using Izotope.Core.Icons;

namespace Izotope.Core.Tests;

public sealed class PngEncoderTests
{
    [Fact]
    public void Encoder_produces_valid_png_structure()
    {
        var icon = new IconRgba();
        icon.Fill(128, 64, 32);
        icon.SetPixel(0, 0, 255, 0, 0);

        var png = PngEncoder.Encode(icon);

        // PNG signature
        Assert.Equal(0x89, png[0]);
        Assert.Equal(0x50, png[1]); // P
        Assert.Equal(0x4E, png[2]); // N
        Assert.Equal(0x47, png[3]); // G

        // Минимальный размер для 32×32 RGBA даже с хорошим сжатием
        Assert.True(png.Length >= 100, $"PNG too small: {png.Length} bytes");

        // Заканчивается на IEND
        var footer = System.Text.Encoding.ASCII.GetString(png[^8..^4]);
        Assert.Equal("IEND", footer);

        // IHDR chunk: ищем по сигнатуре, а не по смещению
        var ihdrIdx = IndexOf(png, "IHDR"u8);
        Assert.True(ihdrIdx >= 0, "IHDR chunk not found");
    }

    private static int IndexOf(byte[] data, ReadOnlySpan<byte> pattern)
    {
        for (var i = 0; i <= data.Length - pattern.Length; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length; j++)
                if (data[i + j] != pattern[j]) { match = false; break; }
            if (match) return i;
        }
        return -1;
    }

    [Fact]
    public void Encoder_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => PngEncoder.Encode(null!));
    }

    [Fact]
    public void Encoder_produces_deterministic_output()
    {
        var icon1 = new IconRgba();
        icon1.Fill(10, 20, 30);

        var icon2 = new IconRgba();
        icon2.Fill(10, 20, 30);

        var png1 = PngEncoder.Encode(icon1);
        var png2 = PngEncoder.Encode(icon2);

        Assert.Equal(png1, png2);
    }

    [Fact]
    public void Encoder_sets_correct_color_type_in_IHDR()
    {
        var icon = new IconRgba();
        icon.Fill(0, 0, 0, 128);

        var png = PngEncoder.Encode(icon);
        Assert.True(png.Length > 0);

        // Структура IHDR: type(4) + width(4) + height(4) + bit_depth(1) + color_type(1)
        var ihdrIdx = IndexOf(png, "IHDR"u8);
        Assert.True(ihdrIdx >= 0, "IHDR not found");
        var colorType = png[ihdrIdx + 13]; // type(4) + length(4) + width(4) + height(4) + bit_depth(1)
        Assert.Equal(6, colorType); // 6 = RGBA
    }
}