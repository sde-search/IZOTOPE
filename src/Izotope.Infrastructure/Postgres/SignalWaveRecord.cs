namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Активная распространяющаяся волна импульса сканера или сообщения физического чата.
/// </summary>
public sealed class SignalWaveRecord
{
    public long Id { get; init; }
    public long SenderShipId { get; init; }
    public long SenderPlayerId { get; init; }
    public string Kind { get; init; } = "scan_pulse";
    public long OriginX { get; init; }
    public long OriginY { get; init; }
    public int AngleStart { get; init; }
    public int AngleEnd { get; init; }
    public long Speed { get; init; }
    public long MaxRadius { get; init; }
    public long CurrentRadius { get; init; }
    public string Payload { get; init; } = string.Empty;
    public long CreatedTurn { get; init; }
    public DateTimeOffset EmittedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public long RadiusRemainder { get; init; }
}
