namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Состояние добычи `mining.tN`: последний тик и дробный остаток кванта (1/1_000_000).</summary>
public readonly record struct MiningState(long LastTickTurn, UInt128 Progress)
{
    public static readonly MiningState Initial = new(-1, UInt128.Zero);
}
