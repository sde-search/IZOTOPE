namespace Izotope.Server.Realtime;

/// <summary>
/// Масштаб радара. Вынесен в Realtime, чтобы Features.Radar, Features.Scan и Features.Turns
/// могли использовать его без кросс-ссылок между фичами.
/// </summary>
public sealed class RadarOptions
{
    /// <summary>Legacy-радиус /api/scan; полярный радар его больше не использует.</summary>
    public long PassiveRadius { get; init; } = 15_000;

    /// <summary>Строго малый радиус непосредственного визуального контакта для /api/radar/polar.</summary>
    public long NearPassiveRadius { get; init; } = 300;

    /// <summary>Базовая круговая дальность импульса при 360° и 100% мощности.</summary>
    public long BaseRange360 { get; init; } = 1_000;

    /// <summary>Потолок дальности узкого луча.</summary>
    public long MaxBeamRange { get; init; } = 36_000;

    /// <summary>Минимальная ширина сектора импульса, градусов.</summary>
    public int MinSectorDeg { get; init; } = 10;

    /// <summary>Мощность сканера в процентах (100 = 100%); хук под будущее свойство вещества.</summary>
    public int ScannerPowerPercent { get; init; } = 100;

    /// <summary>Сколько контактов отдать клиенту после точного фильтра.</summary>
    public int MaxContacts { get; init; } = 24;

    /// <summary>Лимит контактов для галактического масштаба карты (scope=galaxy).</summary>
    public int GalaxyMaxContacts { get; init; } = 200;

    /// <summary>Потолок строк из квадрата индекса, чтобы плотный сектор не читал всю галактику.</summary>
    public int CandidateCap { get; init; } = 2_000;

    /// <summary>Режим симуляции: realtime (1 Гц) или hourly (наследие).</summary>
    public string SimulationMode { get; init; } = "realtime";

    /// <summary>Минимальная скорость импульса в realtime, ед./с.</summary>
    public long WaveRealtimeMinSpeedUnitsPerSec { get; init; } = 300;

    /// <summary>Множитель скорости импульса в realtime: baseSignalSpeed(ед./ч) × множитель, ед./с.</summary>
    public long WaveRealtimeSpeedMultiplier { get; init; } = 8;
}
