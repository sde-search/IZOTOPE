using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.Scan;

/// <summary>
/// Ответ GET /api/scan/waves: всегда стабильный <c>originGlyph</c>;
/// сырые <c>originX/originY</c> — только для админ-карты.
/// </summary>
public static class WaveDescription
{
    public static IReadOnlyList<object> Describe(
        IEnumerable<SignalWaveRecord> waves,
        GlyphCodec codec,
        bool includeRawCoordinates)
    {
        ArgumentNullException.ThrowIfNull(waves);
        ArgumentNullException.ThrowIfNull(codec);
        var result = new List<object>();
        foreach (var w in waves)
        {
            var originGlyph = codec.EncodeStable(w.OriginX, w.OriginY);
            result.Add(includeRawCoordinates
                ? new
                {
                    id = w.Id,
                    kind = w.Kind,
                    originGlyph,
                    originX = w.OriginX,
                    originY = w.OriginY,
                    angleStart = w.AngleStart,
                    angleEnd = w.AngleEnd,
                    speed = w.Speed,
                    currentRadius = w.CurrentRadius,
                    maxRadius = w.MaxRadius,
                }
                : new
                {
                    id = w.Id,
                    kind = w.Kind,
                    originGlyph,
                    angleStart = w.AngleStart,
                    angleEnd = w.AngleEnd,
                    speed = w.Speed,
                    currentRadius = w.CurrentRadius,
                    maxRadius = w.MaxRadius,
                });
        }

        return result;
    }
}
