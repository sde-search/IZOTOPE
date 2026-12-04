namespace Izotope.Server.Features.Turns;

/// <summary>
/// Настройки симуляции ходов.
/// AllowManualTick — ТОЛЬКО для dev/тест-режима; в боевой игре время идёт
/// автоматически по часовому таймеру без ручной прокрутки.
/// </summary>
public sealed class TurnOptions
{
    public bool AllowManualTick { get; init; } = true;
}
