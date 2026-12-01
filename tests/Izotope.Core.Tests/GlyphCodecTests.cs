using Izotope.Infrastructure.Glyphs;

namespace Izotope.Core.Tests;

public sealed class GlyphCodecTests
{
    [Fact]
    public void Roundtrip_keeps_coordinates_including_negatives()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.Encode(-500_000, 42);

        Assert.Contains("::", glyph, StringComparison.Ordinal);
        Assert.True(codec.TryDecode(glyph, out var x, out var y));
        Assert.Equal(-500_000, x);
        Assert.Equal(42, y);
    }

    [Fact]
    public void Tampered_glyph_is_rejected_without_coordinates()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.Encode(10, 20);
        var chars = glyph.ToCharArray();
        chars[2] = chars[2] == '0' ? '1' : '0';
        var broken = new string(chars);

        Assert.False(codec.TryDecode(broken, out _, out _));
    }

    [Fact]
    public void Other_secret_cannot_read_the_glyph()
    {
        var glyph = new GlyphCodec("one").Encode(3, 4);
        Assert.False(new GlyphCodec("two").TryDecode(glyph, out _, out _));
    }
}
