namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный план расхода топлива за один часовой тик полёта.
/// Инвариант: FuelToBurn уходит в SYNTHESIS_VAULT (101), SlagProduced чеканится в трюм (216).
/// </summary>
public readonly record struct FuelBurnPlan(
    UInt128 FuelToBurn,
    UInt128 SlagProduced,
    UInt128 EntropyRemainder);
