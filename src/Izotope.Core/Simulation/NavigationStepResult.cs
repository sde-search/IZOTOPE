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
}