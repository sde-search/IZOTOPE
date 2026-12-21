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
        var speedPerHour = Math.Max(1L, wave.Speed);
        var (bearing, distance) =
            PolarProjection.Compute(observerX, observerY, wave.OriginX, wave.OriginY);
        var remainingSeconds = Math.Max(0L, wave.MaxRadius - wave.CurrentRadius) * 3600.0 / speedPerHour;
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
            WaveSpeedUnitsPerSec = wave.Speed / 3600.0,
            EmittedAtUtc = wave.EmittedAtUtc,
            AnchorUtc = anchorUtc,
            ExpiresAtUtc = anchorUtc.AddSeconds(remainingSeconds),
        };
    }

    public static PolarEchoDto ToEchoDto(
        RadarEchoRecord echo,
        long observerX,
        long observerY,
        string? entityId = null,
        bool? charted = null,
        string? discoveryStatus = null)
    {
        var (bearing, distance) =
            PolarProjection.Compute(observerX, observerY, echo.TargetX, echo.TargetY);
        var resolvedStatus = !string.IsNullOrWhiteSpace(discoveryStatus)
            ? discoveryStatus
            : string.IsNullOrWhiteSpace(echo.DiscoveryStatus) ? "transient" : echo.DiscoveryStatus;
        return new PolarEchoDto
        {
            EchoId = echo.Id,
            WaveId = echo.WaveId,
            EntityId = entityId ?? (echo.TargetEntityId.HasValue
                ? echo.TargetEntityId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : string.Empty),
            Charted = charted ?? echo.Charted,
            Glyph = echo.TargetGlyph,
            BearingDeg = bearing,
            Distance = distance,
            SignalStrength = Math.Clamp(echo.SignalStrengthPermille / 1000.0, 0.0, 1.0),
            SignatureClass = echo.SignatureClass,
            DiscoveryStatus = resolvedStatus,
            DetectedAtUtc = echo.DetectedAtUtc,
            ExpiresAtUtc = echo.ExpiresAtUtc,
        };
    }

    public static PolarActiveScanDto ToActiveScanDto(ActiveScanInfo info) => new()
    {
        Active = info.Active,
        WaveId = info.WaveId,
        Kind = info.Kind,
        AngleStart = info.AngleStart,
        AngleEnd = info.AngleEnd,
        CurrentRadius = info.CurrentRadius,
        MaxRadius = info.MaxRadius,
        ExpiresAtUtc = info.ExpiresAtUtc,
        PendingEchoes = info.PendingEchoes,
    };
}
