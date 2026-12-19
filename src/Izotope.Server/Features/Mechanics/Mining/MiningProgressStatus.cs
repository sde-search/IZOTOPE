using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Дробный прогресс добычи: значение в долях 1/1_000_000 кванта.</summary>
public sealed class MiningProgressStatus
{
    public string Value { get; init; } = "0";
    public int Scale { get; init; } = MiningMath.AccumulatorScale;
    public int Permille { get; init; }
}
