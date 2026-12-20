namespace Izotope.Core.Simulation;

/// <summary>Результат целочисленного шага накопителя: целые кванты и новый остаток.</summary>
public readonly record struct AccumulatorStep(UInt128 WholeDelta, long NewRemainder);
