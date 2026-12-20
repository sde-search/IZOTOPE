namespace Izotope.Server.Features.Turns;

/// <summary>
/// Настройки симуляции ходов.
/// AutoTickEnabled / TickIntervalSeconds управляют фоновым часовым таймером.
/// AllowManualTick — ТОЛЬКО для dev/тест-режима (+1ч / +24ч).
/// </summary>
public sealed class TurnOptions
{
    public string SimulationMode { get; init; } = "realtime";
    public bool AutoTickEnabled { get; init; } = true;
    public int TickIntervalSeconds { get; init; } = 1;
    public int DtSeconds { get; init; } = 1;
    public int MaxCatchupDtSeconds { get; init; } = 60;
    public bool AllowManualTick { get; init; } = true;
}
