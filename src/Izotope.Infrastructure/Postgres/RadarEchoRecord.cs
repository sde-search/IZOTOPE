namespace Izotope.Infrastructure.Postgres;

/// <summary>Пришедшее эхо радара, сохранённое для повторного открытия экрана.</summary>
public sealed class RadarEchoRecord
{
    public long Id { get; init; }
    public long ObserverEntityId { get; init; }
    public long ObserverPlayerId { get; init; }
    public long WaveId { get; init; }
    public long? TargetEntityId { get; init; }
    public string TargetGlyph { get; init; } = string.Empty;
    public long TargetX { get; init; }
    public long TargetY { get; init; }
    public string SignatureClass { get; init; } = "unknown_mass";
    public int SignalStrengthPermille { get; init; } = 1000;
    public DateTimeOffset DetectedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public bool Charted { get; init; }
    public string DiscoveryStatus { get; init; } = "transient";
}
