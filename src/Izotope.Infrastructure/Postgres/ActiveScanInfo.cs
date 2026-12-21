namespace Izotope.Infrastructure.Postgres;

/// <summary>Сводка активного сканирования сущности (волна и/или недоставленные эхо), без координат.</summary>
public sealed class ActiveScanInfo
{
    public bool Active { get; init; }
    public long? WaveId { get; init; }
    public string? Kind { get; init; }
    public int? AngleStart { get; init; }
    public int? AngleEnd { get; init; }
    public long? CurrentRadius { get; init; }
    public long? MaxRadius { get; init; }
    public DateTimeOffset? ExpiresAtUtc { get; init; }
    public int PendingEchoes { get; init; }
}
