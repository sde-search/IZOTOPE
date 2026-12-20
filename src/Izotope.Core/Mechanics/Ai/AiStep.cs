namespace Izotope.Core.Mechanics.Ai;

/// <summary>Один шаг программы ИИ: полёт к координатам, добыча свойством или ожидание.</summary>
public sealed record AiStep
{
    public string Type { get; init; } = "";
    public long X { get; init; }
    public long Y { get; init; }
    public int Hours { get; init; }
    public string Property { get; init; } = "";
}
