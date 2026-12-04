namespace Izotope.Server.Features.Turns;

/// <summary>
/// Настройки симуляции ходов.
/// AutoTickEnabled / TickIntervalSeconds управляют фоновым часовым таймером.
/// AllowManualTick — ТОЛЬКО для dev/тест-режима (+1ч / +24ч).
/// </summary>
public sealed class TurnOptions
{
    public bool AutoTickEnabled { get; init; } = true;
    public int TickIntervalSeconds { get; init; } = 3600;
    public bool AllowManualTick { get; init; } = true;
}
