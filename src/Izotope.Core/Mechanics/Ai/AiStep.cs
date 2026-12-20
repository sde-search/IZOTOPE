namespace Izotope.Core.Mechanics.Ai;

/// <summary>Один шаг программы ИИ: полёт к глифу сектора, добыча свойством или ожидание.</summary>
public sealed record AiStep
{
    public string Type { get; init; } = "";
    public string Glyph { get; init; } = "";
    public int Hours { get; init; }
    public string Property { get; init; } = "";
}
