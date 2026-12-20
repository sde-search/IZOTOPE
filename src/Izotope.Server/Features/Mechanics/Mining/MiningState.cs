namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Состояние добычи `mining.tN`: последний тик, дробный остаток кванта, тумблер и выбранное вещество.</summary>
public readonly record struct MiningState(
    long LastTickTurn,
    UInt128 Progress,
    bool Enabled = true,
    uint? SelectedSubstance = null)
{
    public static readonly MiningState Initial = new(-1, UInt128.Zero);
}
