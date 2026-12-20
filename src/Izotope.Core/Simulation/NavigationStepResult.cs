namespace Izotope.Core.Simulation;

/// <summary>
/// Результат одного шага навигации.
/// </summary>
public sealed class NavigationStepResult
{
    /// <summary>Новая координата X после шага.</summary>
    public long NewX { get; init; }

    /// <summary>Новая координата Y после шага.</summary>
    public long NewY { get; init; }

    /// <summary>True, если корабль прибыл в целевую точку.</summary>
    public bool Arrived { get; init; }

    /// <summary>Оставшееся расстояние до цели (в единицах координат).</summary>
    public UInt128 RemainingDistance { get; init; }

    /// <summary>Оставшееся время полёта в секундах (dt-режим).</summary>
    public long RemainingSeconds { get; init; }

    /// <summary>Остаток дистанции (0..3599) для dt-накопителя.</summary>
    public long DistRemainder { get; init; }

    /// <summary>Остаток смещения по X (0..35_999_999) для heading dt-режима.</summary>
    public long RemainderX { get; init; }

    /// <summary>Остаток смещения по Y (0..35_999_999) для heading dt-режима.</summary>
    public long RemainderY { get; init; }
}