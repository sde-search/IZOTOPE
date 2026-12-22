using Izotope.Infrastructure.Glyphs;

namespace Izotope.Core.Tests;

public sealed class GlyphCodecTests
{
    [Fact]
    public void Roundtrip_keeps_coordinates_including_negatives()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.Encode(-500_000, 42);

        Assert.StartsWith("⟨", glyph, StringComparison.Ordinal);
        Assert.EndsWith("⟩", glyph, StringComparison.Ordinal);
        Assert.DoesNotContain("::", glyph, StringComparison.Ordinal);
        Assert.True(codec.TryDecode(glyph, out var x, out var y));
        Assert.Equal(-500_000, x);
        Assert.Equal(42, y);
    }

    [Fact]
    public void Legacy_double_colon_glyph_still_decodes()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.Encode(7, -9);
        var legacy = glyph.Trim('⟨', '⟩').Replace(" ", "::", StringComparison.Ordinal);

        Assert.Contains("::", legacy, StringComparison.Ordinal);
        Assert.True(codec.TryDecode(legacy, out var x, out var y));
        Assert.Equal(7, x);
        Assert.Equal(-9, y);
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
    public void Pasted_glyph_with_caption_and_newlines_still_decodes()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.Encode(-31_437, 6_569);
        var pasted = $"  {glyph.Replace(" ", "\n\t")}\nодин сектор  ";

        Assert.True(codec.TryDecode(pasted, out var x, out var y));
        Assert.Equal(-31_437, x);
        Assert.Equal(6_569, y);
    }

    [Fact]
    public void Stable_glyph_is_deterministic_and_decodes()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var g1 = codec.EncodeStable(-425_800, -1_954_608);
        var g2 = codec.EncodeStable(-425_800, -1_954_608);

        Assert.Equal(g1, g2);
        Assert.True(codec.TryDecode(g1, out var x, out var y));
        Assert.Equal(-425_800, x);
        Assert.Equal(-1_954_608, y);
    }

    [Fact]
    public void Entity_glyph_is_deterministic_separate_namespace_and_roundtrips()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.EncodeEntity(33_720);

        Assert.StartsWith("⟨⟐", glyph, StringComparison.Ordinal);
        Assert.EndsWith("⟩", glyph, StringComparison.Ordinal);
        Assert.Equal(glyph, codec.EncodeEntity(33_720));
        Assert.NotEqual(glyph, codec.EncodeEntity(33_721));
        Assert.NotEqual(glyph, codec.EncodeStable(33_720, 0));
        Assert.True(codec.TryDecodeEntity(glyph, out var entityId));
        Assert.Equal(33_720, entityId);
        // Координатный декодер не принимает объектный глиф и наоборот.
        Assert.False(codec.TryDecode(glyph, out _, out _));
        var coordinate = codec.EncodeStable(10, 20);
        Assert.False(codec.TryDecodeEntity(coordinate, out _));
        Assert.False(codec.TryDecodeEntity("не глиф", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => codec.EncodeEntity(0));

        // Устойчивость к вставке с подписью/переносами и старому разделителю "::".
        var pasted = $"  {glyph.Replace(" ", "\n\t")}\nцель  ";
        Assert.True(codec.TryDecodeEntity(pasted, out var pastedId));
        Assert.Equal(33_720, pastedId);
        var colons = glyph.Replace(" ", "::");
        Assert.True(codec.TryDecodeEntity(colons, out var colonsId));
        Assert.Equal(33_720, colonsId);
    }

    [Fact]
    public void Tampered_entity_glyph_is_rejected_and_other_secret_cannot_read()
    {
        var codec = new GlyphCodec("izotope-dev-glyph-secret");
        var glyph = codec.EncodeEntity(42);
        var chars = glyph.ToCharArray();
        var index = Array.LastIndexOf(chars, ' ');
        var target = index > 0 ? index - 1 : 3;
        chars[target] = chars[target] == 'А' ? 'Б' : 'А';
        Assert.False(codec.TryDecodeEntity(new string(chars), out _));
        Assert.False(new GlyphCodec("other-secret").TryDecodeEntity(glyph, out _));
    }

    [Fact]
    public void Other_secret_cannot_read_the_glyph()
    {
        var glyph = new GlyphCodec("one").Encode(3, 4);
        Assert.False(new GlyphCodec("two").TryDecode(glyph, out _, out _));
    }
}
