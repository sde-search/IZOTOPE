using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Realtime;

/// <summary>Преобразование серверных записей радара в публичные полярные DTO.</summary>
public static class PolarRadarMapper
{
    public static PolarWaveDto ToWaveDto(
        SignalWaveRecord wave,
        long observerEntityId,
        long observerX,
        long observerY,
        GlyphCodec codec,
        int tickIntervalSeconds,
        DateTimeOffset anchorUtc)
    {
        var interval = Math.Max(1, tickIntervalSeconds);
        var (bearing, distance) =
            PolarProjection.Compute(observerX, observerY, wave.OriginX, wave.OriginY);
        var remainingTicks = Math.Ceiling(
            Math.Max(0, wave.MaxRadius - wave.CurrentRadius) / (double)Math.Max(1, wave.Speed));
        return new PolarWaveDto
        {
            WaveId = wave.Id,
            Kind = wave.Kind,
            IsOwn = wave.SenderShipId == observerEntityId,
            OriginGlyph = codec.EncodeStable(wave.OriginX, wave.OriginY),
            OriginBearingDeg = bearing,
            OriginDistance = distance,
            AngleStart = wave.AngleStart,
            AngleEnd = wave.AngleEnd,
            CurrentRadius = wave.CurrentRadius,
            MaxRadius = wave.MaxRadius,
            SpeedPerTick = wave.Speed,
            WaveSpeedUnitsPerSec = (double)wave.Speed / interval,
            EmittedAtUtc = wave.EmittedAtUtc,
            AnchorUtc = anchorUtc,
            ExpiresAtUtc = anchorUtc.AddSeconds(remainingTicks * interval),
        };
    }

    public static PolarEchoDto ToEchoDto(
        RadarEchoRecord echo,
        long observerX,
        long observerY,
        string? entityId = null,
        bool charted = false)
    {
        var (bearing, distance) =
            PolarProjection.Compute(observerX, observerY, echo.TargetX, echo.TargetY);
        return new PolarEchoDto
        {
            EchoId = echo.Id,
            WaveId = echo.WaveId,
            EntityId = entityId ?? (echo.TargetEntityId.HasValue
                ? echo.TargetEntityId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : string.Empty),
            Charted = charted,
            Glyph = echo.TargetGlyph,
            BearingDeg = bearing,
            Distance = distance,
            SignalStrength = Math.Clamp(echo.SignalStrengthPermille / 1000.0, 0.0, 1.0),
            SignatureClass = echo.SignatureClass,
            DetectedAtUtc = echo.DetectedAtUtc,
            ExpiresAtUtc = echo.ExpiresAtUtc,
        };
    }
}
