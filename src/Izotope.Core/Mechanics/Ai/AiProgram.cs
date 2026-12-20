namespace Izotope.Core.Mechanics.Ai;

/// <summary>Программа автоматизации: название, повтор и список шагов (1..20).</summary>
public sealed class AiProgram
{
    public string Name { get; init; } = "";
    public bool Repeat { get; init; }
    public IReadOnlyList<AiStep> Steps { get; init; } = [];
}
