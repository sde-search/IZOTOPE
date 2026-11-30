namespace Izotope.Infrastructure.TigerBeetle;

/// <summary>
/// Настройки подключения к TigerBeetle.
/// </summary>
public sealed class TigerBeetleOptions
{
    /// <summary>Адрес кластера TigerBeetle (по умолчанию localhost:3000).</summary>
    public string Address { get; set; } = "3000";

    /// <summary>ID кластера (из docker-compose: cluster=0).</summary>
    public uint ClusterId { get; set; } = 0;
}