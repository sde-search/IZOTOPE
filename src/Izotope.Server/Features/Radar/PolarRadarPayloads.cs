using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Radar;

/// <summary>Сборка полярных волн и эха наблюдателя без сырых координат.</summary>
internal static class PolarRadarPayloads
{
    public static IReadOnlyList<PolarWaveDto> Waves(
        IReadOnlyList<SignalWaveRecord> all,
        long shipId,
        long x,
        long y,
        bool listening,
        GlyphCodec codec,
        RadarOptions options,
        RadarTimingOptions timing,
        DateTimeOffset anchorUtc)
    {
        var result = new List<PolarWaveDto>();
        var interval = Math.Max(1, timing.TickIntervalSeconds);
        foreach (var wave in all)
        {
            var isOwn = wave.SenderShipId == shipId;
            var (originBearing, originDistance) =
                PolarProjection.Compute(x, y, wave.OriginX, wave.OriginY);
            if (!isOwn)
            {
                if (!listening)
                    continue;
                if (originDistance > wave.CurrentRadius + options.NearPassiveRadius)
                    continue;
            }

            var speedPerHour = Math.Max(1L, wave.Speed);
            var remainingSeconds = Math.Max(0L, wave.MaxRadius - wave.CurrentRadius) * 3600.0 / speedPerHour;
            result.Add(new PolarWaveDto
            {
                WaveId = wave.Id,
                Kind = wave.Kind,
                IsOwn = isOwn,
                OriginGlyph = codec.EncodeStable(wave.OriginX, wave.OriginY),
                OriginBearingDeg = originBearing,
                OriginDistance = originDistance,
                AngleStart = wave.AngleStart,
                AngleEnd = wave.AngleEnd,
                CurrentRadius = wave.CurrentRadius,
                MaxRadius = wave.MaxRadius,
                SpeedPerTick = wave.Speed,
                WaveSpeedUnitsPerSec = wave.Speed / 3600.0,
                EmittedAtUtc = wave.EmittedAtUtc,
                AnchorUtc = anchorUtc,
                ExpiresAtUtc = anchorUtc.AddSeconds(remainingSeconds),
            });
        }

        return result;
    }

    public static IReadOnlyList<PolarEchoDto> Echoes(
        IReadOnlyList<RadarEchoRecord> records,
        long x,
        long y,
        DateTimeOffset serverUtc) =>
        records
            .Where(echo => echo.ExpiresAtUtc > serverUtc)
            .Select(echo => PolarRadarMapper.ToEchoDto(echo, x, y))
            .ToList();
}
