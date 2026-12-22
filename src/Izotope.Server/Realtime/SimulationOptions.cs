namespace Izotope.Server.Realtime;

/// <summary>Общие настройки симуляции реального времени (Realtime-ветка).</summary>
public sealed class SimulationOptions
{
    public string SimulationMode { get; init; } = "realtime";
    public bool AutoTickEnabled { get; init; } = true;
    public int TickIntervalSeconds { get; init; } = 1;
    public int DtSeconds { get; init; } = 1;
    public int FlushIntervalSeconds { get; init; } = 5;
    public int AgingIntervalSeconds { get; init; } = 60;
    public int AntennaSwitchSeconds { get; init; } = 30;
    public int MaxCatchupDtSeconds { get; init; } = 60;
    /// <summary>Шаг материализации орбит в realtime (секунды симуляции); в пошаговом режиме всегда 3600.</summary>
    public int OrbitStepSeconds { get; init; } = 60;
    public bool AllowManualTick { get; init; } = true;
}
