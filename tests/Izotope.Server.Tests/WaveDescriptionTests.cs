using System.Text.Json;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Scan;

namespace Izotope.Server.Tests;

public class WaveDescriptionTests
{
    private static readonly GlyphCodec Codec = new("test-glyph-secret");

    [Fact]
    public void Waves_without_admin_have_origin_glyph_and_no_raw_coordinates()
    {
        var waves = new[] { Wave(1) };

        var described = WaveDescription.Describe(waves, Codec, includeRawCoordinates: false);
        var json = JsonSerializer.SerializeToElement(described);

        var item = Assert.Single(json.EnumerateArray());
        Assert.Equal(Codec.EncodeStable(100, 200), item.GetProperty("originGlyph").GetString());
        Assert.False(item.TryGetProperty("originX", out _));
        Assert.False(item.TryGetProperty("originY", out _));
        Assert.Equal("scan_pulse", item.GetProperty("kind").GetString());
    }

    [Fact]
    public void Waves_with_admin_keep_raw_origin_coordinates()
    {
        var waves = new[] { Wave(1) };

        var described = WaveDescription.Describe(waves, Codec, includeRawCoordinates: true);
        var json = JsonSerializer.SerializeToElement(described);

        var item = Assert.Single(json.EnumerateArray());
        Assert.Equal(Codec.EncodeStable(100, 200), item.GetProperty("originGlyph").GetString());
        Assert.Equal(100, item.GetProperty("originX").GetInt64());
        Assert.Equal(200, item.GetProperty("originY").GetInt64());
    }

    private static SignalWaveRecord Wave(long id) => new()
    {
        Id = id,
        Kind = "scan_pulse",
        OriginX = 100,
        OriginY = 200,
        AngleStart = 0,
        AngleEnd = 360,
        Speed = 50,
        CurrentRadius = 10,
        MaxRadius = 100,
    };
}
